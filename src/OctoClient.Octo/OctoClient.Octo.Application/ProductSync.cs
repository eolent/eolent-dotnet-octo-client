using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>What a product sync did.</summary>
/// <param name="Added">Products added to the mirror.</param>
/// <param name="Updated">Products of the mirror that changed (their fields, options or units).</param>
/// <param name="Removed">Products the supplier no longer lists, removed with their options and units.</param>
public sealed record ProductSyncResult(int Added, int Updated, int Removed);

/// <summary>
/// The product sync: reads every page of <c>GET /products</c> first, and only then changes the mirror, in one unit of work. A sync whose calls fail changes nothing (the last mirror stays) and
/// answers <c>409</c>.
/// </summary>
public sealed class ProductSync
{
    private const int MaxPages = 10_000;
    private readonly ISupplierClient _supplier;
    private readonly IOctoMirrorStore _mirror;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;

    /// <summary>Creates the sync.</summary>
    public ProductSync(ISupplierClient supplier, IOctoMirrorStore mirror, IUnitOfWork unit, IIdGenerator ids, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        ArgumentNullException.ThrowIfNull(mirror);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        _supplier = supplier;
        _mirror = mirror;
        _unit = unit;
        _ids = ids;
        _time = time;
    }

    /// <summary>Runs the sync; a failed call to the supplier is a 409 and leaves the mirror as it was.</summary>
    public async Task<ProductSyncResult> SyncAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SupplierProduct> listed;
        try
        {
            listed = await ReadAllAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SupplierCallException failure)
        {
            throw OctoErrors.Supplier(failure);
        }

        var result = await ApplyAsync(listed, cancellationToken).ConfigureAwait(false);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    private async Task<IReadOnlyList<SupplierProduct>> ReadAllAsync(CancellationToken cancellationToken)
    {
        var all = new List<SupplierProduct>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var result = await _supplier.GetProductsAsync(cursor, cancellationToken).ConfigureAwait(false);
            all.AddRange(result.Items);
            if (string.IsNullOrEmpty(result.NextCursor))
            {
                return all;
            }

            if (!seen.Add(result.NextCursor))
            {
                throw new SupplierCallException(SupplierFailure.Refused, "PAGINATION_LOOP", "The supplier sent the same Octo-Next-Page cursor twice.");
            }

            cursor = result.NextCursor;
        }

        throw new SupplierCallException(SupplierFailure.Refused, "TOO_MANY_PAGES", $"The supplier's product list has more than {MaxPages} pages.");
    }

    private async Task<ProductSyncResult> ApplyAsync(IReadOnlyList<SupplierProduct> listed, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var products = await _mirror.ProductsAsync(cancellationToken).ConfigureAwait(false);
        var options = await _mirror.OptionsAsync([.. products.Select(static p => p.Id)], cancellationToken).ConfigureAwait(false);
        var units = await _mirror.UnitsAsync([.. options.Select(static o => o.Id)], cancellationToken).ConfigureAwait(false);
        var byKey = products.ToDictionary(static p => p.SupplierId, StringComparer.Ordinal);
        var wanted = new Dictionary<string, SupplierProduct>(StringComparer.Ordinal);
        foreach (var product in listed)
        {
            wanted.TryAdd(product.Id, product);
        }

        int added = 0, updated = 0, removed = 0;
        foreach (var source in wanted.Values)
        {
            if (byKey.TryGetValue(source.Id, out var row))
            {
                var changed = Set(row, source);
                changed |= SyncOptions(row.Id, source.Options, options, units, now);
                if (changed)
                {
                    row.UpdatedAt = now;
                    updated++;
                }
            }
            else
            {
                row = new Product { Id = _ids.NewId(), SupplierId = source.Id, CreatedAt = now, UpdatedAt = now };
                Set(row, source);
                _mirror.Add(row);
                SyncOptions(row.Id, source.Options, [], [], now);
                added++;
            }
        }

        foreach (var row in products.Where(p => !wanted.ContainsKey(p.SupplierId)))
        {
            foreach (var option in options.Where(o => o.ProductId == row.Id))
            {
                RemoveOption(option, units);
            }

            _mirror.Remove(row);
            removed++;
        }

        return new ProductSyncResult(added, updated, removed);
    }

    private bool SyncOptions(Guid productId, IReadOnlyList<SupplierOption> sources, IReadOnlyList<ProductOption> allOptions, IReadOnlyList<ProductUnit> allUnits, DateTimeOffset now)
    {
        var changed = false;
        var existing = allOptions.Where(o => o.ProductId == productId).ToList();
        var wanted = sources.GroupBy(static o => o.Id, StringComparer.Ordinal).Select(static g => g.First()).ToList();
        foreach (var source in wanted)
        {
            var row = existing.FirstOrDefault(o => string.Equals(o.SupplierId, source.Id, StringComparison.Ordinal));
            if (row is null)
            {
                row = new ProductOption { Id = _ids.NewId(), ProductId = productId, SupplierId = source.Id, CreatedAt = now, UpdatedAt = now };
                _mirror.Add(row);
                changed = true;
            }

            var name = Fit(source.Name, CreateProductOptionValidator.NameLength);
            if (row.Name != name || row.IsDefault != source.IsDefault)
            {
                row.Name = name;
                row.IsDefault = source.IsDefault;
                row.UpdatedAt = now;
                changed = true;
            }

            changed |= SyncUnits(row.Id, source.Units, allUnits, now);
        }

        foreach (var row in existing.Where(o => !wanted.Exists(w => string.Equals(w.Id, o.SupplierId, StringComparison.Ordinal))))
        {
            RemoveOption(row, allUnits);
            changed = true;
        }

        return changed;
    }

    private bool SyncUnits(Guid optionId, IReadOnlyList<SupplierUnit> sources, IReadOnlyList<ProductUnit> allUnits, DateTimeOffset now)
    {
        var changed = false;
        var existing = allUnits.Where(u => u.ProductOptionId == optionId).ToList();
        var wanted = sources.GroupBy(static u => u.Id, StringComparer.Ordinal).Select(static g => g.First()).ToList();
        foreach (var source in wanted)
        {
            var row = existing.FirstOrDefault(u => string.Equals(u.SupplierId, source.Id, StringComparison.Ordinal));
            if (row is null)
            {
                row = new ProductUnit { Id = _ids.NewId(), ProductOptionId = optionId, SupplierId = source.Id, CreatedAt = now, UpdatedAt = now };
                _mirror.Add(row);
                changed = true;
            }

            var name = Fit(source.Name, CreateProductUnitValidator.NameLength);
            var type = FitOrNull(source.Type, CreateProductUnitValidator.TypeLength);
            if (row.Name != name || row.Type != type)
            {
                row.Name = name;
                row.Type = type;
                row.UpdatedAt = now;
                changed = true;
            }
        }

        foreach (var row in existing.Where(u => !wanted.Exists(w => string.Equals(w.Id, u.SupplierId, StringComparison.Ordinal))))
        {
            _mirror.Remove(row);
            changed = true;
        }

        return changed;
    }

    private void RemoveOption(ProductOption option, IReadOnlyList<ProductUnit> allUnits)
    {
        foreach (var unit in allUnits.Where(u => u.ProductOptionId == option.Id))
        {
            _mirror.Remove(unit);
        }

        _mirror.Remove(option);
    }

    private static bool Set(Product row, SupplierProduct source)
    {
        var name = Fit(source.Name, CreateProductValidator.NameLength);
        var zone = FitOrNull(source.TimeZone, CreateProductValidator.TimeZoneLength);
        var currency = FitOrNull(source.DefaultCurrency, CreateProductValidator.DefaultCurrencyLength);
        if (row.Name == name && row.TimeZone == zone && row.DefaultCurrency == currency)
        {
            return false;
        }

        row.Name = name;
        row.TimeZone = zone;
        row.DefaultCurrency = currency;
        return true;
    }

    private static string Fit(string text, int length) => text.Length <= length ? text : text[..length];

    private static string? FitOrNull(string? text, int length) => text is null ? null : Fit(text, length);
}
