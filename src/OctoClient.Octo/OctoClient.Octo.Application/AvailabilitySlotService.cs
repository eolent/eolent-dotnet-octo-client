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

/// <summary>The use cases of AvailabilitySlot. A use case validates, changes the entity and commits through the unit of work; the Api layer only translates HTTP.</summary>
public sealed class AvailabilitySlotService : IAvailabilitySlotLookup
{
    private readonly IAvailabilitySlotStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;
    private readonly IProductOptionLookup _productOptionLookup;

    /// <summary>Creates the service.</summary>
    public AvailabilitySlotService(IAvailabilitySlotStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, IProductOptionLookup productOptionLookup)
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

    /// <summary>Creates a AvailabilitySlot.</summary>
    public async Task<AvailabilitySlot> CreateAsync(CreateAvailabilitySlot request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new CreateAvailabilitySlotValidator().Validate(request).ThrowIfInvalid();
        if (request.ProductOptionId is { } productOptionId && await _productOptionLookup.GetAsync(productOptionId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productOptionId")]);
        }

        var now = _time.GetUtcNow();
        var entity = new AvailabilitySlot { Id = _ids.NewId(), SupplierId = request.SupplierId, ProductOptionId = request.ProductOptionId!.Value, LocalDate = request.LocalDate!.Value, LocalDateTimeStart = request.LocalDateTimeStart, LocalDateTimeEnd = request.LocalDateTimeEnd, AllDay = request.AllDay, Available = request.Available, Status = request.Status, Vacancies = request.Vacancies, Capacity = request.Capacity, CreatedAt = now, UpdatedAt = now };
        _store.Add(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>One AvailabilitySlot of the current tenant; <see cref="EolentException.NotFound"/> when there is none (an id of another tenant is the same 404).</summary>
    public async Task<AvailabilitySlot> GetRequiredAsync(Guid id, CancellationToken cancellationToken)
        => await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();

    /// <summary>Applies a change to a loaded AvailabilitySlot and saves it. The caller has already checked the precondition of the version.</summary>
    public async Task UpdateAsync(AvailabilitySlot entity, UpdateAvailabilitySlot change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(change);
        new UpdateAvailabilitySlotValidator().Validate(change).ThrowIfInvalid();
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

        if (change.Cleared.Contains("localDate"))
        {
            throw new EolentValidationException([ValidationItem.Required("/localDate")]);
        }

        if (change.Cleared.Contains("localDateTimeStart"))
        {
            throw new EolentValidationException([ValidationItem.Required("/localDateTimeStart")]);
        }

        if (change.Cleared.Contains("status"))
        {
            throw new EolentValidationException([ValidationItem.Required("/status")]);
        }
        var changed = false;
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

        if (change.LocalDate is not null)
        {
            entity.LocalDate = change.LocalDate.Value;
            changed = true;
        }

        if (change.LocalDateTimeStart is not null)
        {
            entity.LocalDateTimeStart = change.LocalDateTimeStart;
            changed = true;
        }

        if (change.LocalDateTimeEnd is not null)
        {
            entity.LocalDateTimeEnd = change.LocalDateTimeEnd;
            changed = true;
        }

        if (change.Cleared.Contains("localDateTimeEnd"))
        {
            entity.LocalDateTimeEnd = null;
            changed = true;
        }

        if (change.AllDay is not null)
        {
            entity.AllDay = change.AllDay;
            changed = true;
        }

        if (change.Cleared.Contains("allDay"))
        {
            entity.AllDay = null;
            changed = true;
        }

        if (change.Available is not null)
        {
            entity.Available = change.Available;
            changed = true;
        }

        if (change.Cleared.Contains("available"))
        {
            entity.Available = null;
            changed = true;
        }

        if (change.Status is not null)
        {
            entity.Status = change.Status;
            changed = true;
        }

        if (change.Vacancies is not null)
        {
            entity.Vacancies = change.Vacancies;
            changed = true;
        }

        if (change.Cleared.Contains("vacancies"))
        {
            entity.Vacancies = null;
            changed = true;
        }

        if (change.Capacity is not null)
        {
            entity.Capacity = change.Capacity;
            changed = true;
        }

        if (change.Cleared.Contains("capacity"))
        {
            entity.Capacity = null;
            changed = true;
        }

        if (changed)
        {
            entity.UpdatedAt = _time.GetUtcNow();
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>How many rows of the current tenant pass the filter.</summary>
    public Task<int> CountAsync(AvailabilitySlotFilter filter, CancellationToken cancellationToken) => _store.CountAsync(filter, cancellationToken);

    /// <summary>The rows whose SupplierId contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="IAvailabilitySlotLookup.MaxItems"/>): the search of the list (<c>q</c>).</summary>
    public async Task<IReadOnlyList<AvailabilitySlot>> FindAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IAvailabilitySlotLookup.MaxItems);
        return await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A page of the list.</summary>
    public Task<AvailabilitySlotPage> ListAsync(int limit, AvailabilitySlotPosition? after, AvailabilitySlotFilter filter, CancellationToken cancellationToken)
        => _store.ListAsync(limit, after, filter, cancellationToken);

    /// <inheritdoc />
    public async Task<AvailabilitySlotInfo?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : Info(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AvailabilitySlotInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Count, IAvailabilitySlotLookup.MaxItems);
        var found = await _store.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AvailabilitySlotInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IAvailabilitySlotLookup.MaxItems);
        var found = await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    private static AvailabilitySlotInfo Info(AvailabilitySlot entity) => new(entity.Id, entity.SupplierId);
}
