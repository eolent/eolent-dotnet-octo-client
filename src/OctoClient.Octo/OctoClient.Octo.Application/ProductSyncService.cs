using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using Microsoft.Extensions.Logging;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>What a sync changed: products added, products whose fields, options or units changed, and products removed.</summary>
/// <param name="Added">Products the mirror did not have.</param>
/// <param name="Updated">Products that changed (their own fields, or any of their options or units).</param>
/// <param name="Removed">Products the supplier no longer lists, removed with their options and units.</param>
public sealed record ProductSyncResult(int Added, int Updated, int Removed);

/// <summary>
/// The product sync: reads every product of the supplier, then makes the mirror (products, options, units) equal to it in one commit. The supplier is called before any transaction starts; when the call
/// fails nothing is written, the mirror stays as it was, and the failure is raised as a 409 problem (<see cref="OctoErrors" />).
/// </summary>
public sealed partial class ProductSyncService
{
    private readonly ISupplierClient _supplier;
    private readonly IProductMirrorStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;
    private readonly ILogger<ProductSyncService> _logger;
    private readonly List<Guid> _removedOptions = [];

    /// <summary>Creates the service.</summary>
    public ProductSyncService(ISupplierClient supplier, IProductMirrorStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, ILogger<ProductSyncService> logger)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _supplier = supplier;
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
        _logger = logger;
    }

    /// <summary>Runs the sync now.</summary>
    /// <exception cref="EolentException">409 <c>Octo.Supplier.Refused</c>, <c>Octo.Supplier.NoAnswer</c> or <c>Octo.Supplier.NotConfigured</c>: the mirror was not changed.</exception>
    public async Task<ProductSyncResult> SyncAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SupplierProduct> products;
        try
        {
            // Outside any transaction: the outcome is written after the call.
            products = await _supplier.GetProductsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SupplierCallException exception)
        {
            LogSyncFailed(_logger, exception.Failure, exception.SupplierError, exception.Status);
            throw OctoErrors.From(exception);
        }

        Validate(products);
        return await _unit.ExecuteSerializableAsync(ct => ApplyAsync(products, ct), cancellationToken).ConfigureAwait(false);
    }

    // A supplier that lists the same id twice is not a mirror we can make: refuse it like any other bad answer, before anything is written.
    private static void Validate(IReadOnlyList<SupplierProduct> products)
    {
        static bool Unique(IEnumerable<string> ids) => ids.GroupBy(static id => id, StringComparer.Ordinal).All(static g => g.Count() == 1);
        if (!Unique(products.Select(static p => p.Id))
            || products.Any(static p => !Unique(p.Options.Select(static o => o.Id)) || p.Options.Any(static o => !Unique(o.Units.Select(static u => u.Id)))))
        {
            throw OctoErrors.From(new SupplierCallException(SupplierFailure.Refused, "DUPLICATE_ID", 200, "The supplier listed the same product, option or unit id twice."));
        }

        var ids = products.Select(static p => p.Id).Concat(products.SelectMany(static p => p.Options.Select(static o => o.Id))).Concat(products.SelectMany(static p => p.Options.SelectMany(static o => o.Units.Select(static u => u.Id))));
        if (ids.Any(static id => id.Length is 0 or > CreateProductValidator.SupplierIdLength))
        {
            throw OctoErrors.From(new SupplierCallException(SupplierFailure.Refused, "INVALID_ID", 200, "The supplier sent an empty id or one longer than the mirror keeps."));
        }
    }

    private async Task<ProductSyncResult> ApplyAsync(IReadOnlyList<SupplierProduct> products, CancellationToken cancellationToken)
    {
        var mirror = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var now = _time.GetUtcNow();
        var existing = mirror.Products.ToDictionary(static p => p.SupplierId, StringComparer.Ordinal);
        var optionsOf = mirror.Options.ToLookup(static o => o.ProductId);
        var unitsOf = mirror.Units.ToLookup(static u => u.ProductOptionId);
        int added = 0, updated = 0, removed = 0;
        _removedOptions.Clear();

        foreach (var source in products)
        {
            if (existing.Remove(source.Id, out var product))
            {
                var changed = Copy(source, product);
                changed |= SyncOptions(source, product.Id, optionsOf[product.Id].ToList(), unitsOf, now);
                if (changed)
                {
                    product.UpdatedAt = now;
                    updated++;
                }
            }
            else
            {
                product = new Product { Id = _ids.NewId(), SupplierId = source.Id, CreatedAt = now, UpdatedAt = now };
                Copy(source, product);
                _store.Add(product);
                SyncOptions(source, product.Id, [], unitsOf, now);
                added++;
            }
        }

        // What is left is no longer listed: remove it with its options and units.
        foreach (var gone in existing.Values)
        {
            foreach (var option in optionsOf[gone.Id])
            {
                RemoveOption(option, unitsOf);
            }

            _store.Remove(gone);
            removed++;
        }

        // A removed option takes its availability slots with it.
        await _store.RemoveSlotsAsync(_removedOptions, cancellationToken).ConfigureAwait(false);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new ProductSyncResult(added, updated, removed);
    }

    private bool SyncOptions(SupplierProduct source, Guid productId, List<ProductOption> current, ILookup<Guid, ProductUnit> unitsOf, DateTimeOffset now)
    {
        var changed = false;
        var byId = current.ToDictionary(static o => o.SupplierId, StringComparer.Ordinal);
        foreach (var item in source.Options)
        {
            if (byId.Remove(item.Id, out var option))
            {
                var optionChanged = Copy(item, option);
                optionChanged |= SyncUnits(item, option.Id, unitsOf[option.Id].ToList(), now);
                if (optionChanged)
                {
                    option.UpdatedAt = now;
                    changed = true;
                }
            }
            else
            {
                option = new ProductOption { Id = _ids.NewId(), ProductId = productId, SupplierId = item.Id, CreatedAt = now, UpdatedAt = now };
                Copy(item, option);
                _store.Add(option);
                SyncUnits(item, option.Id, [], now);
                changed = true;
            }
        }

        foreach (var gone in byId.Values)
        {
            RemoveOption(gone, unitsOf);
            changed = true;
        }

        return changed;
    }

    private bool SyncUnits(SupplierOption source, Guid optionId, List<ProductUnit> current, DateTimeOffset now)
    {
        var changed = false;
        var byId = current.ToDictionary(static u => u.SupplierId, StringComparer.Ordinal);
        foreach (var item in source.Units)
        {
            if (byId.Remove(item.Id, out var unit))
            {
                if (Copy(item, unit))
                {
                    unit.UpdatedAt = now;
                    changed = true;
                }
            }
            else
            {
                unit = new ProductUnit { Id = _ids.NewId(), ProductOptionId = optionId, SupplierId = item.Id, CreatedAt = now, UpdatedAt = now };
                Copy(item, unit);
                _store.Add(unit);
                changed = true;
            }
        }

        foreach (var gone in byId.Values)
        {
            _store.Remove(gone);
            changed = true;
        }

        return changed;
    }

    private void RemoveOption(ProductOption option, ILookup<Guid, ProductUnit> unitsOf)
    {
        foreach (var unit in unitsOf[option.Id])
        {
            _store.Remove(unit);
        }

        _store.Remove(option);
        _removedOptions.Add(option.Id);
    }

    private static bool Copy(SupplierProduct source, Product target)
    {
        var name = Fit(source.InternalName, CreateProductValidator.NameLength) ?? source.Id;
        var changed = Set(target.Name, name, v => target.Name = v!);
        changed |= Set(target.InternalName, Fit(source.InternalName, CreateProductValidator.InternalNameLength), v => target.InternalName = v);
        changed |= Set(target.TimeZone, Fit(source.TimeZone, CreateProductValidator.TimeZoneLength), v => target.TimeZone = v);
        changed |= Set(target.DefaultCurrency, Fit(source.DefaultCurrency, CreateProductValidator.DefaultCurrencyLength), v => target.DefaultCurrency = v);
        changed |= Set(target.AvailabilityType, Fit(source.AvailabilityType, CreateProductValidator.AvailabilityTypeLength), v => target.AvailabilityType = v);
        return changed;
    }

    private static bool Copy(SupplierOption source, ProductOption target)
    {
        var changed = Set(target.Name, Fit(source.InternalName, CreateProductOptionValidator.NameLength), v => target.Name = v);
        changed |= Set(target.InternalName, Fit(source.InternalName, CreateProductOptionValidator.InternalNameLength), v => target.InternalName = v);
        if (target.IsDefault != source.IsDefault)
        {
            target.IsDefault = source.IsDefault;
            changed = true;
        }

        return changed;
    }

    private static bool Copy(SupplierUnit source, ProductUnit target)
    {
        var changed = Set(target.InternalName, Fit(source.InternalName, CreateProductUnitValidator.InternalNameLength), v => target.InternalName = v);
        changed |= Set(target.Type, Fit(source.Type, CreateProductUnitValidator.TypeLength), v => target.Type = v);
        changed |= Set(target.Reference, Fit(source.Reference, CreateProductUnitValidator.ReferenceLength), v => target.Reference = v);
        return changed;
    }

    private static bool Set(string? current, string? value, Action<string?> assign)
    {
        if (string.Equals(current, value, StringComparison.Ordinal))
        {
            return false;
        }

        assign(value);
        return true;
    }

    // A text longer than its column is cut, never refused: the mirror shows what the supplier sends as far as it fits.
    private static string? Fit(string? value, int length) => value is null || value.Length <= length ? value : value[..length];

    [LoggerMessage(Level = LogLevel.Warning, Message = "The product sync failed ({Failure}, supplier error {SupplierError}, status {Status}); the mirror was kept as it was")]
    private static partial void LogSyncFailed(ILogger logger, SupplierFailure failure, string supplierError, int? status);
}
