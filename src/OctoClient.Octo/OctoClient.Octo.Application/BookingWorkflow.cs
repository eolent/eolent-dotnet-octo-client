using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Persistence;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>
/// The actions of a booking that call the supplier (decision 7 of the brief). Every call follows the same steps, so no call to the supplier runs inside a database transaction:
/// <list type="number">
/// <item>the state machine is checked; an action it does not allow is a 409 without a call;</item>
/// <item>the booking is committed in <c>Unknown</c> (in flight): a process that stops during the call leaves it there, and a second concurrent action loses the version race (412) instead of calling twice;</item>
/// <item>the supplier is called, with no transaction open;</item>
/// <item>the outcome is committed: the supplier's answer is copied; a refusal restores the state before the call and records <c>lastError</c> (409); no answer leaves the booking in <c>Unknown</c> with its read-back scheduled (200).</item>
/// </list>
/// </summary>
public sealed class BookingWorkflow
{
    private readonly IOctoMirrorStore _mirror;
    private readonly IAvailabilitySlotStore _slots;
    private readonly IProductOptionStore _options;
    private readonly IProductStore _products;
    private readonly IProductUnitStore _units;
    private readonly ISupplierClient _supplier;
    private readonly IUnitOfWork _unit;
    private readonly TimeProvider _time;

    /// <summary>Creates the workflow.</summary>
    public BookingWorkflow(IOctoMirrorStore mirror, IAvailabilitySlotStore slots, IProductOptionStore options, IProductStore products, IProductUnitStore units, ISupplierClient supplier, IUnitOfWork unit, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(mirror);
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(supplier);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(time);
        _mirror = mirror;
        _slots = slots;
        _options = options;
        _products = products;
        _units = units;
        _supplier = supplier;
        _unit = unit;
        _time = time;
    }

    /// <summary>Reserves a draft at the supplier (<c>POST /bookings</c> with the booking's uuid).</summary>
    public async Task<Booking> ReserveAsync(Booking booking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        Require(booking, BookingAction.Reserve);
        var request = await RequestOfAsync(booking, cancellationToken).ConfigureAwait(false);
        return await PerformAsync(booking, BookingAction.Reserve, BookingStatus.OnHold, ct => _supplier.CreateBookingAsync(request, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Confirms a booking on hold with the contact's name and e-mail.</summary>
    public async Task<Booking> ConfirmAsync(Booking booking, string fullName, string emailAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        Require(booking, BookingAction.Confirm);
        booking.ContactFullName = fullName;
        booking.ContactEmailAddress = emailAddress;
        return await PerformAsync(booking, BookingAction.Confirm, BookingStatus.Confirmed, ct => _supplier.ConfirmBookingAsync(booking.Uuid!, fullName, emailAddress, booking.ResellerReference, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cancels a booking on hold or confirmed.</summary>
    public Task<Booking> CancelAsync(Booking booking, string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        Require(booking, BookingAction.Cancel);
        return PerformAsync(booking, BookingAction.Cancel, BookingStatus.Cancelled, ct => _supplier.CancelBookingAsync(booking.Uuid!, reason, ct), cancellationToken);
    }

    /// <summary>Extends the hold of a booking on hold.</summary>
    public Task<Booking> ExtendAsync(Booking booking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        Require(booking, BookingAction.Extend);
        return PerformAsync(booking, BookingAction.Extend, booking.Status!, ct => _supplier.ExtendBookingAsync(booking.Uuid!, ct), cancellationToken);
    }

    /// <summary>
    /// Reads the booking back from the supplier (<c>GET /bookings/{uuid}</c>) and copies its state. For a booking in <c>Unknown</c>: a supplier that has no booking with the uuid moves it back to
    /// <c>Draft</c>; any other error, or no answer, keeps it in <c>Unknown</c> and schedules the next read-back later than the last.
    /// </summary>
    public Task<Booking> ReadBackAsync(Booking booking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        Require(booking, BookingAction.ReadBack);
        return PerformAsync(booking, BookingAction.ReadBack, booking.Status!, ct => _supplier.GetBookingAsync(booking.Uuid!, ct), cancellationToken);
    }

    /// <summary>Gives up a booking in <c>Unknown</c>: <c>Failed</c>, without a call to the supplier.</summary>
    public async Task<Booking> MarkFailedAsync(Booking booking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        Require(booking, BookingAction.MarkFailed);
        booking.Status = BookingStatus.Failed;
        booking.NextReadBackAt = null;
        booking.UpdatedAt = _time.GetUtcNow();
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);
        return booking;
    }

    private static void Require(Booking booking, BookingAction action)
    {
        if (!BookingStateMachine.Allows(booking.Status, action))
        {
            throw OctoErrors.NotAllowed(action.ToString(), booking.Status);
        }
    }

    private async Task<SupplierBookingRequest> RequestOfAsync(Booking booking, CancellationToken cancellationToken)
    {
        var slot = await _slots.GetAsync(booking.AvailabilitySlotId, cancellationToken).ConfigureAwait(false);
        var option = slot is null ? null : await _options.GetAsync(slot.ProductOptionId, cancellationToken).ConfigureAwait(false);
        var product = option is null ? null : await _products.GetAsync(option.ProductId, cancellationToken).ConfigureAwait(false);
        if (slot is null || option is null || product is null)
        {
            // The mirror no longer has the slot (a later refresh or sync removed it): nothing to send.
            throw OctoErrors.Supplier(new SupplierCallException(SupplierFailure.NotSent, "SLOT_NOT_IN_MIRROR", "The availability slot of the booking is no longer in the mirror; refresh the availability and create a new booking."));
        }

        var items = await _mirror.UnitItemsAsync(booking.Id, cancellationToken).ConfigureAwait(false);
        var units = await _units.GetManyAsync([.. items.Select(static i => i.ProductUnitId).Distinct()], cancellationToken).ConfigureAwait(false);
        var unitIds = items.Select(i => units.FirstOrDefault(u => u.Id == i.ProductUnitId)?.SupplierId).OfType<string>().ToList();
        return new SupplierBookingRequest(booking.Uuid!, product.SupplierId, option.SupplierId, slot.SupplierId, unitIds, booking.ResellerReference);
    }

    private async Task<Booking> PerformAsync(Booking booking, BookingAction action, string fallback, Func<CancellationToken, Task<SupplierBooking>> call, CancellationToken cancellationToken)
    {
        var before = booking.Status!;
        var attempts = booking.ReadBackAttempts ?? 0;

        // In flight: committed before the call, so the call runs with no transaction open and a crash during it leaves the booking in Unknown.
        booking.Status = BookingStatus.Unknown;
        booking.NextReadBackAt = null;
        booking.UpdatedAt = _time.GetUtcNow();
        await _unit.CommitAsync(cancellationToken).ConfigureAwait(false);

        SupplierBooking answer;
        try
        {
            answer = await call(cancellationToken).ConfigureAwait(false);
        }
        catch (SupplierCallException failure) when (failure.Failure == SupplierFailure.NoAnswer)
        {
            // The supplier may have done it: Unknown until a read-back says what it did.
            await StayUnknownAsync(booking, failure, before == BookingStatus.Unknown ? attempts + 1 : 0).ConfigureAwait(false);
            return booking;
        }
        catch (SupplierCallException failure) when (before == BookingStatus.Unknown && action == BookingAction.ReadBack && failure.IsUnknownBooking)
        {
            // The supplier never made it: back to a draft, which may be reserved again with the same uuid.
            booking.Status = BookingStatus.Draft;
            booking.SupplierStatus = null;
            booking.SupplierReference = null;
            booking.UtcExpiresAt = null;
            booking.ReadBackAttempts = null;
            booking.LastError = OctoErrors.LastError(failure);
            booking.UpdatedAt = _time.GetUtcNow();
            await _unit.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return booking;
        }
        catch (SupplierCallException failure)
        {
            if (before == BookingStatus.Unknown)
            {
                // Any other error keeps a booking in Unknown.
                await StayUnknownAsync(booking, failure, attempts + 1).ConfigureAwait(false);
            }
            else
            {
                // A refusal, or a call that was never sent: the state does not change.
                booking.Status = before;
                booking.LastError = OctoErrors.LastError(failure);
                booking.UpdatedAt = _time.GetUtcNow();
                await _unit.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw OctoErrors.Supplier(failure);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Not a failure of the supplier (a bug, a store that is down): what the supplier did is not known, so the booking stays in Unknown with its read-back scheduled.
            await StayUnknownAsync(booking, null, 0).ConfigureAwait(false);
            throw;
        }
        catch (OperationCanceledException)
        {
            // The caller went away during the call; the request may have left.
            await StayUnknownAsync(booking, null, 0).ConfigureAwait(false);
            throw;
        }

        booking.Status = BookingStateMachine.FromSupplier(answer.Status, fallback == BookingStatus.Unknown ? before : fallback);
        booking.SupplierStatus = answer.Status ?? booking.SupplierStatus;
        booking.SupplierReference = answer.SupplierReference ?? booking.SupplierReference;
        booking.UtcExpiresAt = answer.UtcExpiresAt;
        booking.LastError = null;
        booking.ReadBackAttempts = null;
        booking.NextReadBackAt = null;
        booking.UpdatedAt = _time.GetUtcNow();
        await _unit.CommitAsync(CancellationToken.None).ConfigureAwait(false);
        return booking;
    }

    private async Task StayUnknownAsync(Booking booking, SupplierCallException? failure, int attempts)
    {
        var now = _time.GetUtcNow();
        booking.Status = BookingStatus.Unknown;
        booking.ReadBackAttempts = attempts;
        booking.NextReadBackAt = now + BookingStateMachine.ReadBackDelay(attempts);
        booking.LastError = failure is null ? "NO_ANSWER: the outcome of the call is not known." : OctoErrors.LastError(failure);
        booking.UpdatedAt = now;
        await _unit.CommitAsync(CancellationToken.None).ConfigureAwait(false);
    }
}

