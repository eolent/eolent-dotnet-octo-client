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

/// <summary>The use cases of Booking. A use case validates, changes the entity and commits through the unit of work; the Api layer only translates HTTP.</summary>
public sealed class BookingService : IBookingLookup
{
    private readonly IBookingStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;
    private readonly IAvailabilitySlotLookup _availabilitySlotLookup;

    /// <summary>Creates the service.</summary>
    public BookingService(IBookingStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, IAvailabilitySlotLookup availabilitySlotLookup)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
        ArgumentNullException.ThrowIfNull(availabilitySlotLookup);
        _availabilitySlotLookup = availabilitySlotLookup;
    }

    /// <summary>Creates a Booking.</summary>
    public async Task<Booking> CreateAsync(CreateBooking request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new CreateBookingValidator().Validate(request).ThrowIfInvalid();
        if (request.AvailabilitySlotId is { } availabilitySlotId && await _availabilitySlotLookup.GetAsync(availabilitySlotId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/availabilitySlotId")]);
        }

        var now = _time.GetUtcNow();
        var id = _ids.NewId();
        // The uuid sent to the supplier is made with the draft and never changes: a repeated POST /bookings names the same booking.
        var entity = new Booking { Id = id, Uuid = _ids.NewId().ToString(), ResellerReference = request.ResellerReference, AvailabilitySlotId = request.AvailabilitySlotId!.Value, Status = CreateBookingValidator.StatusDefault, CreatedAt = now, UpdatedAt = now };
        _store.Add(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>One Booking of the current tenant; <see cref="EolentException.NotFound"/> when there is none (an id of another tenant is the same 404).</summary>
    public async Task<Booking> GetRequiredAsync(Guid id, CancellationToken cancellationToken)
        => await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();

    /// <summary>Applies a change to a loaded Booking and saves it. The caller has already checked the precondition of the version.</summary>
    public async Task UpdateAsync(Booking entity, UpdateBooking change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(change);
        new UpdateBookingValidator().Validate(change).ThrowIfInvalid();
        if (change.AvailabilitySlotId is { } availabilitySlotId && await _availabilitySlotLookup.GetAsync(availabilitySlotId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/availabilitySlotId")]);
        }

        if (change.Cleared.Contains("availabilitySlotId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/availabilitySlotId")]);
        }
        var changed = false;
        if (change.ResellerReference is not null)
        {
            entity.ResellerReference = change.ResellerReference;
            changed = true;
        }

        if (change.Cleared.Contains("resellerReference"))
        {
            entity.ResellerReference = null;
            changed = true;
        }

        if (change.AvailabilitySlotId is not null)
        {
            entity.AvailabilitySlotId = change.AvailabilitySlotId.Value;
            changed = true;
        }

        if (changed)
        {
            entity.UpdatedAt = _time.GetUtcNow();
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>How many rows of the current tenant pass the filter.</summary>
    public Task<int> CountAsync(BookingFilter filter, CancellationToken cancellationToken) => _store.CountAsync(filter, cancellationToken);

    /// <summary>The rows whose ResellerReference contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="IBookingLookup.MaxItems"/>): the search of the list (<c>q</c>).</summary>
    public async Task<IReadOnlyList<Booking>> FindAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IBookingLookup.MaxItems);
        return await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A page of the list.</summary>
    public Task<BookingPage> ListAsync(int limit, BookingPosition? after, BookingFilter filter, CancellationToken cancellationToken)
        => _store.ListAsync(limit, after, filter, cancellationToken);

    /// <inheritdoc />
    public async Task<BookingInfo?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : Info(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Count, IBookingLookup.MaxItems);
        var found = await _store.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IBookingLookup.MaxItems);
        var found = await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    private static BookingInfo Info(Booking entity) => new(entity.Id, entity.ResellerReference ?? string.Empty);
}
