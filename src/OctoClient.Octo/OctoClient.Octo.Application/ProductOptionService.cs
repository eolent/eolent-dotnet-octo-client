using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using Eolent.Kernel.Validation;
using OctoClient.Octo.Contracts;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>The use cases of ProductOption. A use case validates, changes the entity and commits through the unit of work; the Api layer only translates HTTP.</summary>
public sealed class ProductOptionService : IProductOptionLookup
{
    private readonly IProductOptionStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;
    private readonly IProductLookup _productLookup;

    /// <summary>Creates the service.</summary>
    public ProductOptionService(IProductOptionStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, IProductLookup productLookup)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
        ArgumentNullException.ThrowIfNull(productLookup);
        _productLookup = productLookup;
    }

    /// <summary>Creates a ProductOption.</summary>
    public async Task<ProductOption> CreateAsync(CreateProductOption request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new CreateProductOptionValidator().Validate(request).ThrowIfInvalid();
        if (request.ProductId is { } productId && await _productLookup.GetAsync(productId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productId")]);
        }

        var now = _time.GetUtcNow();
        var entity = new ProductOption { Id = _ids.NewId(), Name = request.Name, SupplierId = request.SupplierId, ProductId = request.ProductId!.Value, InternalName = request.InternalName, IsDefault = request.IsDefault, CreatedAt = now, UpdatedAt = now };
        _store.Add(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>One ProductOption of the current tenant; <see cref="EolentException.NotFound"/> when there is none (an id of another tenant is the same 404).</summary>
    public async Task<ProductOption> GetRequiredAsync(Guid id, CancellationToken cancellationToken)
        => await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();

    /// <summary>Applies a change to a loaded ProductOption and saves it. The caller has already checked the precondition of the version.</summary>
    public async Task UpdateAsync(ProductOption entity, UpdateProductOption change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(change);
        new UpdateProductOptionValidator().Validate(change).ThrowIfInvalid();
        if (change.ProductId is { } productId && await _productLookup.GetAsync(productId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productId")]);
        }

        if (change.Cleared.Contains("supplierId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/supplierId")]);
        }

        if (change.Cleared.Contains("productId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/productId")]);
        }
        var changed = false;
        if (change.Name is not null)
        {
            entity.Name = change.Name;
            changed = true;
        }

        if (change.Cleared.Contains("name"))
        {
            entity.Name = null;
            changed = true;
        }

        if (change.SupplierId is not null)
        {
            entity.SupplierId = change.SupplierId;
            changed = true;
        }

        if (change.ProductId is not null)
        {
            entity.ProductId = change.ProductId.Value;
            changed = true;
        }

        if (change.InternalName is not null)
        {
            entity.InternalName = change.InternalName;
            changed = true;
        }

        if (change.Cleared.Contains("internalName"))
        {
            entity.InternalName = null;
            changed = true;
        }

        if (change.IsDefault is not null)
        {
            entity.IsDefault = change.IsDefault;
            changed = true;
        }

        if (change.Cleared.Contains("isDefault"))
        {
            entity.IsDefault = null;
            changed = true;
        }

        if (changed)
        {
            entity.UpdatedAt = _time.GetUtcNow();
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>How many rows of the current tenant pass the filter.</summary>
    public Task<int> CountAsync(ProductOptionFilter filter, CancellationToken cancellationToken) => _store.CountAsync(filter, cancellationToken);

    /// <summary>The rows whose SupplierId contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="IProductOptionLookup.MaxItems"/>): the search of the list (<c>q</c>).</summary>
    public async Task<IReadOnlyList<ProductOption>> FindAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IProductOptionLookup.MaxItems);
        return await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A page of the list.</summary>
    public Task<ProductOptionPage> ListAsync(int limit, ProductOptionPosition? after, ProductOptionFilter filter, CancellationToken cancellationToken)
        => _store.ListAsync(limit, after, filter, cancellationToken);

    /// <inheritdoc />
    public async Task<ProductOptionInfo?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : Info(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductOptionInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Count, IProductOptionLookup.MaxItems);
        var found = await _store.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductOptionInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IProductOptionLookup.MaxItems);
        var found = await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    private static ProductOptionInfo Info(ProductOption entity) => new(entity.Id, entity.SupplierId);
}
