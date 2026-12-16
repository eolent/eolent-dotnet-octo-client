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
    private readonly IBookingStore _bookings;
    private readonly IProductUnitStore _units;

    /// <summary>Creates the service.</summary>
    public BookingUnitItemService(IBookingUnitItemStore store, IUnitOfWork unit, IIdGenerator ids, TimeProvider time, IBookingStore bookings, IProductUnitStore units)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(bookings);
        ArgumentNullException.ThrowIfNull(units);
        _store = store;
        _unit = unit;
        _ids = ids;
        _time = time;
        _bookings = bookings;
        _units = units;
    }

    /// <summary>
    /// Adds a unit to a draft booking. The unit must be one of the booking's option (400 at <c>/productUnitId</c> otherwise); a booking that is no longer a draft is a 409: what the supplier holds
    /// is changed only by the booking's actions.
    /// </summary>
    public async Task<BookingUnitItem> CreateAsync(CreateBookingUnitItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new CreateBookingUnitItemValidator().Validate(request).ThrowIfInvalid();
        var booking = await _bookings.GetAsync(request.BookingId!.Value, cancellationToken).ConfigureAwait(false)
            ?? throw new EolentValidationException([ValidationItem.Invalid("/bookingId")]);
        var productUnit = await _units.GetAsync(request.ProductUnitId!.Value, cancellationToken).ConfigureAwait(false);
        if (productUnit is null || productUnit.ProductOptionId != booking.ProductOptionId)
        {
            throw new EolentValidationException([ValidationItem.Invalid("/productUnitId")]);
        }

        RequireDraft(booking);
        var now = _time.GetUtcNow();
        var entity = new BookingUnitItem { Id = _ids.NewId(), SupplierUnitId = productUnit.SupplierId, BookingId = booking.Id, ProductUnitId = productUnit.Id, CreatedAt = now, UpdatedAt = now };
        _store.Add(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entity;
    }

    /// <summary>One BookingUnitItem of the current tenant; <see cref="EolentException.NotFound"/> when there is none (an id of another tenant is the same 404).</summary>
    public async Task<BookingUnitItem> GetRequiredAsync(Guid id, CancellationToken cancellationToken)
        => await _store.GetAsync(id, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();

    /// <summary>Removes a unit from a draft booking (409 once the booking is no longer a draft). The caller has already checked the precondition of the version.</summary>
    public async Task DeleteAsync(BookingUnitItem entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var booking = await _bookings.GetAsync(entity.BookingId, cancellationToken).ConfigureAwait(false);
        if (booking is not null)
        {
            RequireDraft(booking);
        }

        _store.Remove(entity);
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void RequireDraft(Booking booking)
    {
        if (booking.Status != BookingStatus.Draft)
        {
            throw OctoErrors.NotAllowed(booking.Status ?? string.Empty, "changeUnitItems");
        }
    }

    /// <summary>How many rows of the current tenant pass the filter.</summary>
    public Task<int> CountAsync(BookingUnitItemFilter filter, CancellationToken cancellationToken) => _store.CountAsync(filter, cancellationToken);

    /// <summary>The rows whose SupplierUnitId contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="IBookingUnitItemLookup.MaxItems"/>): the search of the list (<c>q</c>).</summary>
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

    private static BookingUnitItemInfo Info(BookingUnitItem entity) => new(entity.Id, entity.SupplierUnitId ?? string.Empty);
}
