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

/// <summary>The use cases of ProductUnit. A use case validates, changes the entity and commits through the unit of work; the Api layer only translates HTTP.</summary>
public sealed class ProductUnitService : IProductUnitLookup
{
    private readonly IProductUnitStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;
    private readonly IProductOptionLookup _productOptionLookup;

    /// <summary>Creates the service.</summary>
    public ProductUnitService(IProductUnitStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, IProductOptionLookup productOptionLookup)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
        ArgumentNullException.ThrowIfNull(productOptionLookup);
        _productOptionLookup = productOptionLookup;
    }

    /// <summary>Creates a ProductUnit.</summary>
    public async Task<ProductUnit> CreateAsync(CreateProductUnit request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new CreateProductUnitValidator().Validate(request).ThrowIfInvalid();
        if (request.ProductOptionId is { } productOptionId && await _productOptionLookup.GetAsync(productOptionId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productOptionId")]);
        }

        var now = _time.GetUtcNow();
        var entity = new ProductUnit { Id = _ids.NewId(), InternalName = request.InternalName, SupplierId = request.SupplierId, ProductOptionId = request.ProductOptionId!.Value, Type = request.Type, Reference = request.Reference, CreatedAt = now, UpdatedAt = now };
        _store.Add(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>One ProductUnit of the current tenant; <see cref="EolentException.NotFound"/> when there is none (an id of another tenant is the same 404).</summary>
    public async Task<ProductUnit> GetRequiredAsync(Guid id, CancellationToken cancellationToken)
        => await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();

    /// <summary>Applies a change to a loaded ProductUnit and saves it. The caller has already checked the precondition of the version.</summary>
    public async Task UpdateAsync(ProductUnit entity, UpdateProductUnit change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(change);
        new UpdateProductUnitValidator().Validate(change).ThrowIfInvalid();
        if (change.ProductOptionId is { } productOptionId && await _productOptionLookup.GetAsync(productOptionId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productOptionId")]);
        }

        if (change.Cleared.Contains("supplierId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/supplierId")]);
        }

        if (change.Cleared.Contains("productOptionId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/productOptionId")]);
        }
        var changed = false;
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

        if (change.SupplierId is not null)
        {
            entity.SupplierId = change.SupplierId;
            changed = true;
        }

        if (change.ProductOptionId is not null)
        {
            entity.ProductOptionId = change.ProductOptionId.Value;
            changed = true;
        }

        if (change.Type is not null)
        {
            entity.Type = change.Type;
            changed = true;
        }

        if (change.Cleared.Contains("type"))
        {
            entity.Type = null;
            changed = true;
        }

        if (change.Reference is not null)
        {
            entity.Reference = change.Reference;
            changed = true;
        }

        if (change.Cleared.Contains("reference"))
        {
            entity.Reference = null;
            changed = true;
        }

        if (changed)
        {
            entity.UpdatedAt = _time.GetUtcNow();
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>How many rows of the current tenant pass the filter.</summary>
    public Task<int> CountAsync(ProductUnitFilter filter, CancellationToken cancellationToken) => _store.CountAsync(filter, cancellationToken);

    /// <summary>The rows whose SupplierId contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="IProductUnitLookup.MaxItems"/>): the search of the list (<c>q</c>).</summary>
    public async Task<IReadOnlyList<ProductUnit>> FindAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IProductUnitLookup.MaxItems);
        return await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A page of the list.</summary>
    public Task<ProductUnitPage> ListAsync(int limit, ProductUnitPosition? after, ProductUnitFilter filter, CancellationToken cancellationToken)
        => _store.ListAsync(limit, after, filter, cancellationToken);

    /// <inheritdoc />
    public async Task<ProductUnitInfo?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : Info(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductUnitInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Count, IProductUnitLookup.MaxItems);
        var found = await _store.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductUnitInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IProductUnitLookup.MaxItems);
        var found = await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    private static ProductUnitInfo Info(ProductUnit entity) => new(entity.Id, entity.SupplierId);
}
