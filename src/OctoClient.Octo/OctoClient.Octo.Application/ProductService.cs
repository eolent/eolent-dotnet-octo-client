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

/// <summary>The use cases of Product. A use case validates, changes the entity and commits through the unit of work; the Api layer only translates HTTP.</summary>
public sealed class ProductService : IProductLookup
{
    private readonly IProductStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;

    /// <summary>Creates the service.</summary>
    public ProductService(IProductStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
    }

    /// <summary>Creates a Product.</summary>
    public async Task<Product> CreateAsync(CreateProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new CreateProductValidator().Validate(request).ThrowIfInvalid();

        var now = _time.GetUtcNow();
        var entity = new Product { Id = _ids.NewId(), Name = request.Name, SupplierId = request.SupplierId, InternalName = request.InternalName, TimeZone = request.TimeZone, DefaultCurrency = request.DefaultCurrency, AvailabilityType = request.AvailabilityType, CreatedAt = now, UpdatedAt = now };
        _store.Add(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>One Product of the current tenant; <see cref="EolentException.NotFound"/> when there is none (an id of another tenant is the same 404).</summary>
    public async Task<Product> GetRequiredAsync(Guid id, CancellationToken cancellationToken)
        => await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();

    /// <summary>Applies a change to a loaded Product and saves it. The caller has already checked the precondition of the version.</summary>
    public async Task UpdateAsync(Product entity, UpdateProduct change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(change);
        new UpdateProductValidator().Validate(change).ThrowIfInvalid();

        if (change.Cleared.Contains("name"))
        {
            throw new EolentValidationException([ValidationItem.Required("/name")]);
        }

        if (change.Cleared.Contains("supplierId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/supplierId")]);
        }
        var changed = false;
        if (change.Name is not null)
        {
            entity.Name = change.Name;
            changed = true;
        }

        if (change.SupplierId is not null)
        {
            entity.SupplierId = change.SupplierId;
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

        if (change.TimeZone is not null)
        {
            entity.TimeZone = change.TimeZone;
            changed = true;
        }

        if (change.Cleared.Contains("timeZone"))
        {
            entity.TimeZone = null;
            changed = true;
        }

        if (change.DefaultCurrency is not null)
        {
            entity.DefaultCurrency = change.DefaultCurrency;
            changed = true;
        }

        if (change.Cleared.Contains("defaultCurrency"))
        {
            entity.DefaultCurrency = null;
            changed = true;
        }

        if (change.AvailabilityType is not null)
        {
            entity.AvailabilityType = change.AvailabilityType;
            changed = true;
        }

        if (change.Cleared.Contains("availabilityType"))
        {
            entity.AvailabilityType = null;
            changed = true;
        }

        if (changed)
        {
            entity.UpdatedAt = _time.GetUtcNow();
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>How many rows of the current tenant pass the filter.</summary>
    public Task<int> CountAsync(ProductFilter filter, CancellationToken cancellationToken) => _store.CountAsync(filter, cancellationToken);

    /// <summary>The rows whose Name contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="IProductLookup.MaxItems"/>): the search of the list (<c>q</c>).</summary>
    public async Task<IReadOnlyList<Product>> FindAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IProductLookup.MaxItems);
        return await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A page of the list.</summary>
    public Task<ProductPage> ListAsync(int limit, ProductPosition? after, ProductFilter filter, CancellationToken cancellationToken)
        => _store.ListAsync(limit, after, filter, cancellationToken);

    /// <inheritdoc />
    public async Task<ProductInfo?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : Info(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Count, IProductLookup.MaxItems);
        var found = await _store.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IProductLookup.MaxItems);
        var found = await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    private static ProductInfo Info(Product entity) => new(entity.Id, entity.Name);
}
