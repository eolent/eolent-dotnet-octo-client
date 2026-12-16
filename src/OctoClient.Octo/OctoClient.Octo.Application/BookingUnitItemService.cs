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

/// <summary>The use cases of BookingUnitItem. A use case validates, changes the entity and commits through the unit of work; the Api layer only translates HTTP.</summary>
public sealed class BookingUnitItemService : IBookingUnitItemLookup
{
    private readonly IBookingUnitItemStore _store;
    private readonly IUnitOfWork _unit;
    private readonly IIdGenerator _ids;
    private readonly TimeProvider _time;
    private readonly IBookingLookup _bookingLookup;
    private readonly IProductUnitLookup _productUnitLookup;
    private readonly IBookingStore _bookings;
    private readonly IProductUnitStore _units;
    private readonly IAvailabilitySlotStore _slots;

    /// <summary>Creates the service.</summary>
    public BookingUnitItemService(IBookingUnitItemStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, IBookingLookup bookingLookup, IProductUnitLookup productUnitLookup, IBookingStore bookings, IProductUnitStore units, IAvailabilitySlotStore slots)
    {
        ArgumentNullException.ThrowIfNull(bookings);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(slots);
        _bookings = bookings;
        _units = units;
        _slots = slots;
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
        ArgumentNullException.ThrowIfNull(bookingLookup);
        _bookingLookup = bookingLookup;
        ArgumentNullException.ThrowIfNull(productUnitLookup);
        _productUnitLookup = productUnitLookup;
    }

    /// <summary>Creates a BookingUnitItem.</summary>
    public async Task<BookingUnitItem> CreateAsync(CreateBookingUnitItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new CreateBookingUnitItemValidator().Validate(request).ThrowIfInvalid();
        if (request.BookingId is { } bookingId && await _bookingLookup.GetAsync(bookingId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/bookingId")]);
        }

        if (request.ProductUnitId is { } productUnitId && await _productUnitLookup.GetAsync(productUnitId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productUnitId")]);
        }

        // Unit items are added only while the booking is a draft, and only units of the option of the booking's slot (rules of the module, by hand).
        var booking = await _bookings.GetAsync(request.BookingId!.Value, cancellationToken).ConfigureAwait(false);
        await RequireDraftAsync(request.BookingId!.Value, cancellationToken).ConfigureAwait(false);
        var unit = await _units.GetAsync(request.ProductUnitId!.Value, cancellationToken).ConfigureAwait(false);
        var slot = booking is null ? null : await _slots.GetAsync(booking.AvailabilitySlotId, cancellationToken).ConfigureAwait(false);
        if (unit is null || (slot is not null && slot.ProductOptionId != unit.ProductOptionId))
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productUnitId")]);
        }

        var now = _time.GetUtcNow();
        var entity = new BookingUnitItem { Id = _ids.NewId(), UnitType = unit.Type ?? request.UnitType, BookingId = request.BookingId!.Value, ProductUnitId = request.ProductUnitId!.Value, CreatedAt = now, UpdatedAt = now };
        _store.Add(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>One BookingUnitItem of the current tenant; <see cref="EolentException.NotFound"/> when there is none (an id of another tenant is the same 404).</summary>
    public async Task<BookingUnitItem> GetRequiredAsync(Guid id, CancellationToken cancellationToken)
        => await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();

    /// <summary>Applies a change to a loaded BookingUnitItem and saves it. The caller has already checked the precondition of the version.</summary>
    public async Task UpdateAsync(BookingUnitItem entity, UpdateBookingUnitItem change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(change);
        new UpdateBookingUnitItemValidator().Validate(change).ThrowIfInvalid();
        if (change.BookingId is { } bookingId && await _bookingLookup.GetAsync(bookingId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/bookingId")]);
        }

        if (change.ProductUnitId is { } productUnitId && await _productUnitLookup.GetAsync(productUnitId, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productUnitId")]);
        }

        if (change.Cleared.Contains("bookingId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/bookingId")]);
        }

        if (change.Cleared.Contains("productUnitId"))
        {
            throw new EolentValidationException([ValidationItem.Required("/productUnitId")]);
        }
        var changed = false;
        if (change.UnitType is not null)
        {
            entity.UnitType = change.UnitType;
            changed = true;
        }

        if (change.Cleared.Contains("unitType"))
        {
            entity.UnitType = null;
            changed = true;
        }

        if (change.BookingId is not null)
        {
            entity.BookingId = change.BookingId.Value;
            changed = true;
        }

        if (change.ProductUnitId is not null)
        {
            entity.ProductUnitId = change.ProductUnitId.Value;
            changed = true;
        }

        if (changed)
        {
            entity.UpdatedAt = _time.GetUtcNow();
        }

        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a loaded BookingUnitItem. The caller has already checked the precondition of the version.</summary>
    public async Task DeleteAsync(BookingUnitItem entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        await RequireDraftAsync(entity.BookingId, cancellationToken).ConfigureAwait(false);
        _store.Remove(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RequireDraftAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _bookings.GetAsync(bookingId, cancellationToken).ConfigureAwait(false);
        if (booking is not null && booking.Status != BookingStatus.Draft)
        {
            throw EolentException.Of(OctoErrors.NotDraft, 409, ("status", booking.Status ?? string.Empty));
        }
    }

    /// <summary>How many rows of the current tenant pass the filter.</summary>
    public Task<int> CountAsync(BookingUnitItemFilter filter, CancellationToken cancellationToken) => _store.CountAsync(filter, cancellationToken);

    /// <summary>The rows whose UnitType contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="IBookingUnitItemLookup.MaxItems"/>): the search of the list (<c>q</c>).</summary>
    public async Task<IReadOnlyList<BookingUnitItem>> FindAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IBookingUnitItemLookup.MaxItems);
        return await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A page of the list.</summary>
    public Task<BookingUnitItemPage> ListAsync(int limit, BookingUnitItemPosition? after, BookingUnitItemFilter filter, CancellationToken cancellationToken)
        => _store.ListAsync(limit, after, filter, cancellationToken);

    /// <inheritdoc />
    public async Task<BookingUnitItemInfo?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _store.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : Info(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingUnitItemInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Count, IBookingUnitItemLookup.MaxItems);
        var found = await _store.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingUnitItemInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IBookingUnitItemLookup.MaxItems);
        var found = await _store.SearchAsync(text, limit, cancellationToken).ConfigureAwait(false);
        return [.. found.Select(Info)];
    }

    private static BookingUnitItemInfo Info(BookingUnitItem entity) => new(entity.Id, entity.UnitType ?? string.Empty);
}
