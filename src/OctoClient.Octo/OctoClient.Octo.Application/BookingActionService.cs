using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Persistence;
using Eolent.Kernel.Validation;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>
/// The actions of a booking (brief, decision 7): <c>reserve</c>, <c>confirm</c>, <c>cancel</c>, <c>extend</c>, <c>read-back</c> and <c>mark-failed</c>, on the state machine of
/// <see cref="BookingStateMachine" />.
/// </summary>
/// <remarks>
/// <para>
/// An action that changes the booking at the supplier runs in three steps, and <b>no call runs inside a transaction</b>: (1) the state is checked (an action the state does not allow is a 409 and calls
/// nobody) and the booking is committed as <see cref="BookingStatus.Unknown" />, with a read-back scheduled; (2) the supplier is called; (3) the outcome is committed. So a booking whose call is under
/// way, or whose process stopped during the call, is already <c>Unknown</c>: a second action on it is refused, and it never sends <c>POST /bookings</c> again; the read-back job resolves it.
/// </para>
/// <para>
/// The outcome: an answer copies the supplier's status, reference and expiry; a refusal (or a connection that is not configured: nothing was sent) puts the state back, records the error in
/// <c>lastError</c> and is a 409; no answer leaves the booking in <c>Unknown</c> and the action answers it (200).
/// </para>
/// </remarks>
public sealed class BookingActionService
{
    /// <summary>How long the read-back job leaves a booking alone while its call is under way.</summary>
    public static readonly TimeSpan InFlightGrace = TimeSpan.FromMinutes(2);

    private readonly IBookingStore _bookings;
    private readonly IBookingUnitItemStore _items;
    private readonly ISupplierClient _supplier;
    private readonly IUnitOfWork _unit;
    private readonly TimeProvider _time;

    /// <summary>Creates the service.</summary>
    public BookingActionService(IBookingStore bookings, IBookingUnitItemStore items, ISupplierClient supplier, IUnitOfWork unit, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(bookings);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(supplier);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(time);
        _bookings = bookings;
        _items = items;
        _supplier = supplier;
        _unit = unit;
        _time = time;
    }

    /// <summary>Sends the draft to the supplier (<c>POST /bookings</c>, never repeated) under its uuid, with one unit item per traveller.</summary>
    public async Task<Booking> ReserveAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await LoadAllowedAsync(bookingId, BookingAction.Reserve, cancellationToken).ConfigureAwait(false);
        var items = await _items.ListForBookingAsync(booking.Id, cancellationToken).ConfigureAwait(false);
        if (items.Count == 0)
        {
            throw EolentException.Of(OctoErrors.BookingNoUnitItems, 409);
        }

        var reservation = new SupplierReservation(
            booking.Uuid,
            booking.SupplierProductId ?? string.Empty,
            booking.SupplierOptionId ?? string.Empty,
            booking.AvailabilityId ?? string.Empty,
            [.. items.Select(static i => i.SupplierUnitId ?? string.Empty)],
            booking.ResellerReference);
        return await ChangeAsync(booking, ct => _supplier.ReserveAsync(reservation, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Confirms a hold with the lead traveller as the contact.</summary>
    public async Task<Booking> ConfirmAsync(Guid bookingId, ConfirmBooking request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        new ConfirmBookingValidator().Validate(request).ThrowIfInvalid();
        var booking = await LoadAllowedAsync(bookingId, BookingAction.Confirm, cancellationToken).ConfigureAwait(false);
        booking.FullName = request.FullName;
        booking.EmailAddress = request.EmailAddress;
        return await ChangeAsync(booking, ct => _supplier.ConfirmAsync(booking.Uuid, request.FullName!, request.EmailAddress!, booking.ResellerReference, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cancels a hold or a confirmed booking.</summary>
    public async Task<Booking> CancelAsync(Guid bookingId, CancelBooking? request, CancellationToken cancellationToken)
    {
        var body = request ?? new CancelBooking(null);
        new CancelBookingValidator().Validate(body).ThrowIfInvalid();
        var booking = await LoadAllowedAsync(bookingId, BookingAction.Cancel, cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(booking, ct => _supplier.CancelAsync(booking.Uuid, body.Reason, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Extends a hold.</summary>
    public async Task<Booking> ExtendAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await LoadAllowedAsync(bookingId, BookingAction.Extend, cancellationToken).ConfigureAwait(false);
        return await ChangeAsync(booking, ct => _supplier.ExtendAsync(booking.Uuid, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the booking back from the supplier (<c>GET /bookings/{uuid}</c>) and copies its state. When the supplier has no booking with the uuid, an <c>Unknown</c> (or draft) booking goes back
    /// to <c>Draft</c>: the lost <c>POST /bookings</c> never made it; any other booking keeps its state and the answer is a 409. Any other failure keeps the state, records the error, schedules the
    /// next read-back of an <c>Unknown</c> booking with a growing delay, and is a 409.
    /// </summary>
    public async Task<Booking> ReadBackAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await LoadAllowedAsync(bookingId, BookingAction.ReadBack, cancellationToken).ConfigureAwait(false);
        SupplierBooking answer;
        try
        {
            answer = await _supplier.GetBookingAsync(booking.Uuid, cancellationToken).ConfigureAwait(false);
        }
        catch (SupplierCallException failure)
        {
            var now = _time.GetUtcNow();
            booking.UpdatedAt = now;
            if (IsNoSuchBooking(failure) && booking.Status is BookingStatus.Unknown or BookingStatus.Draft)
            {
                booking.Status = BookingStatus.Draft;
                booking.SupplierStatus = null;
                booking.SupplierReference = null;
                booking.UtcExpiresAt = null;
                booking.LastError = null;
                booking.ReadBackAttempts = 0;
                booking.NextReadBackAt = null;
                await SaveAsync(cancellationToken).ConfigureAwait(false);
                return booking;
            }

            booking.LastError = Describe(failure);
            if (booking.Status == BookingStatus.Unknown)
            {
                var attempts = (booking.ReadBackAttempts ?? 0) + 1;
                booking.ReadBackAttempts = attempts;
                booking.NextReadBackAt = now + BookingStateMachine.ReadBackDelay(attempts);
            }

            await SaveAsync(cancellationToken).ConfigureAwait(false);
            throw OctoErrors.From(failure);
        }

        Copy(booking, answer, booking.Status);
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        return booking;
    }

    /// <summary>Gives up an <c>Unknown</c> booking: <c>Failed</c>, without a call. A later read-back still copies the supplier's state if the supplier holds it after all.</summary>
    public async Task<Booking> MarkFailedAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await LoadAllowedAsync(bookingId, BookingAction.MarkFailed, cancellationToken).ConfigureAwait(false);
        booking.Status = BookingStatus.Failed;
        booking.NextReadBackAt = null;
        booking.UpdatedAt = _time.GetUtcNow();
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        return booking;
    }

    /// <summary>The ids of the <c>Unknown</c> bookings whose scheduled read-back is due, at most <paramref name="limit" />.</summary>
    public Task<IReadOnlyList<Guid>> ListDueForReadBackAsync(int limit, CancellationToken cancellationToken)
        => _bookings.ListDueForReadBackAsync(_time.GetUtcNow(), limit, cancellationToken);

    // OCTO answers a uuid it does not know with INVALID_BOOKING_UUID (a 400 on the supplier we test against); a plain 404 says the same.
    internal static bool IsNoSuchBooking(SupplierCallException failure)
        => failure.Failure == SupplierFailure.Refused
            && (failure.Status == 404 || failure.SupplierError.StartsWith("INVALID_BOOKING_UUID", StringComparison.Ordinal));

    private async Task<Booking> LoadAllowedAsync(Guid bookingId, BookingAction action, CancellationToken cancellationToken)
    {
        var booking = await _bookings.GetAsync(bookingId, cancellationToken).ConfigureAwait(false) ?? throw EolentException.NotFound();
        if (!BookingStateMachine.Allows(booking.Status, action))
        {
            throw OctoErrors.NotAllowed(booking.Status, action.ToString());
        }

        return booking;
    }

    private async Task<Booking> ChangeAsync(Booking booking, Func<CancellationToken, Task<SupplierBooking>> call, CancellationToken cancellationToken)
    {
        // (1) Unknown before the call, committed: whatever happens next, the booking is never sent twice by a second action, and a stop during the call leaves it to the read-back.
        var previous = booking.Status;
        var now = _time.GetUtcNow();
        booking.Status = BookingStatus.Unknown;
        booking.NextReadBackAt = now + InFlightGrace;
        booking.UpdatedAt = now;
        await SaveAsync(cancellationToken).ConfigureAwait(false);

        // (2) The call, outside any transaction.
        SupplierBooking answer;
        try
        {
            answer = await call(cancellationToken).ConfigureAwait(false);
        }
        catch (SupplierCallException failure)
        {
            // (3) The outcome of a failure.
            now = _time.GetUtcNow();
            booking.LastError = Describe(failure);
            booking.UpdatedAt = now;
            if (failure.Failure == SupplierFailure.NoAnswer)
            {
                booking.ReadBackAttempts = 0;
                booking.NextReadBackAt = now + BookingStateMachine.ReadBackDelay(0);
                await SaveAsync(cancellationToken).ConfigureAwait(false);
                return booking;
            }

            booking.Status = previous;
            booking.NextReadBackAt = null;
            await SaveAsync(cancellationToken).ConfigureAwait(false);
            throw OctoErrors.From(failure);
        }

        // (3) The outcome of an answer.
        Copy(booking, answer, previous);
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        return booking;
    }

    // The supplier's answer is the truth: its status (ours from it, or `fallback` for a status we do not map), its reference and the expiry of a hold.
    private void Copy(Booking booking, SupplierBooking answer, string fallback)
    {
        var now = _time.GetUtcNow();
        booking.Status = BookingStateMachine.FromSupplier(answer.Status, fallback);
        booking.SupplierStatus = Cut(answer.Status, CreateBookingValidator.SupplierStatusLength);
        booking.SupplierReference = answer.SupplierReference is null ? booking.SupplierReference : Cut(answer.SupplierReference, CreateBookingValidator.SupplierReferenceLength);
        booking.UtcExpiresAt = answer.UtcExpiresAt;
        booking.LastError = null;
        booking.ReadBackAttempts = 0;

        // A status we cannot map while Unknown stays Unknown: the job reads it back again later.
        booking.NextReadBackAt = booking.Status == BookingStatus.Unknown ? now + BookingStateMachine.ReadBackDelay(0) : null;
        booking.UpdatedAt = now;
    }

    // A lost race (a read-back or mark-failed while our call was under way) leaves the booking as the other writer made it: still Unknown, or the supplier's state, or Failed by a person.
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            throw EolentException.Of(OctoErrors.BookingChanged, 409);
        }
    }

    private static string Describe(SupplierCallException failure)
        => Cut(failure.SupplierError + ": " + failure.Message, CreateBookingValidator.LastErrorLength);

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
}
