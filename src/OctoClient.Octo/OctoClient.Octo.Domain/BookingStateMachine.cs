using System;

namespace OctoClient.Octo.Domain;

/// <summary>The states of a booking of ours (<see cref="Booking.Status" />). The supplier's own status is kept beside it in <see cref="Booking.SupplierStatus" />.</summary>
public static class BookingStatus
{
    /// <summary>Made here, not yet sent: its unit items may change.</summary>
    public const string Draft = "Draft";

    /// <summary>The supplier holds it (OCTO <c>ON_HOLD</c>) until <see cref="Booking.UtcExpiresAt" />.</summary>
    public const string OnHold = "OnHold";

    /// <summary>The supplier confirmed it.</summary>
    public const string Confirmed = "Confirmed";

    /// <summary>The supplier cancelled it.</summary>
    public const string Cancelled = "Cancelled";

    /// <summary>The supplier let the hold expire.</summary>
    public const string Expired = "Expired";

    /// <summary>Given up by a person (<c>mark-failed</c>) after the supplier's state could not be learnt.</summary>
    public const string Failed = "Failed";

    /// <summary>A call that changes the booking at the supplier got no answer, or is under way: what the supplier holds is not known until a read-back.</summary>
    public const string Unknown = "Unknown";
}

/// <summary>What a person or the read-back job can do to a booking.</summary>
public enum BookingAction
{
    /// <summary>OCTO <c>POST /bookings</c>: the supplier holds the draft's units.</summary>
    Reserve,

    /// <summary>OCTO <c>POST /bookings/{uuid}/confirm</c>.</summary>
    Confirm,

    /// <summary>OCTO <c>POST /bookings/{uuid}/cancel</c>.</summary>
    Cancel,

    /// <summary>OCTO <c>POST /bookings/{uuid}/extend</c>.</summary>
    Extend,

    /// <summary>OCTO <c>GET /bookings/{uuid}</c>: copy what the supplier holds.</summary>
    ReadBack,

    /// <summary>Give up an <see cref="BookingStatus.Unknown" /> booking; no call.</summary>
    MarkFailed,
}

/// <summary>
/// The state machine of a booking (brief, decision 7). It says which action a state allows, before any call to the supplier, and turns the supplier's status into ours. An action that is not
/// allowed is refused without a call. In <see cref="BookingStatus.Unknown" /> only <see cref="BookingAction.ReadBack" /> and <see cref="BookingAction.MarkFailed" /> are allowed, so a booking whose
/// <c>POST /bookings</c> got no answer never sends it again.
/// </summary>
public static class BookingStateMachine
{
    /// <summary>Whether <paramref name="action" /> is allowed in <paramref name="status" />.</summary>
    public static bool Allows(string status, BookingAction action) => action switch
    {
        BookingAction.Reserve => status == BookingStatus.Draft,
        BookingAction.Confirm => status == BookingStatus.OnHold,
        BookingAction.Extend => status == BookingStatus.OnHold,
        BookingAction.Cancel => status is BookingStatus.OnHold or BookingStatus.Confirmed,

        // A GET changes nothing at the supplier: allowed in every state, so a booking that the supplier holds after all (a lost answer, a person's mark-failed) can still be learnt.
        BookingAction.ReadBack => true,
        BookingAction.MarkFailed => status == BookingStatus.Unknown,
        _ => false,
    };

    /// <summary>Whether <paramref name="action" /> changes the booking at the supplier: then the booking is <see cref="BookingStatus.Unknown" /> while the call is under way.</summary>
    public static bool ChangesSupplier(BookingAction action) => action is BookingAction.Reserve or BookingAction.Confirm or BookingAction.Cancel or BookingAction.Extend;

    /// <summary>
    /// Our state for the supplier's OCTO status. A status OCTO may add later, or one that names no state of ours (<c>QUOTE</c>), keeps <paramref name="current" />.
    /// </summary>
    /// <param name="supplierStatus">The supplier's <c>status</c>.</param>
    /// <param name="current">Our state before the answer.</param>
    public static string FromSupplier(string? supplierStatus, string current) => supplierStatus?.ToUpperInvariant() switch
    {
        "ON_HOLD" => BookingStatus.OnHold,

        // PENDING: the supplier took the confirmation and decides later; REDEEMED and NO_SHOW come after a confirmation.
        "CONFIRMED" or "PENDING" or "REDEEMED" or "NO_SHOW" => BookingStatus.Confirmed,

        // REJECTED: the supplier declined it; REBOOKED: replaced by another booking. Neither holds anything any more.
        "CANCELLED" or "REJECTED" or "REBOOKED" => BookingStatus.Cancelled,
        "EXPIRED" => BookingStatus.Expired,
        _ => current,
    };

    /// <summary>The wait before the next scheduled read-back of an <see cref="BookingStatus.Unknown" /> booking: one minute, doubled after each failed attempt, at most six hours.</summary>
    /// <param name="attempts">The read-backs that failed so far.</param>
    public static TimeSpan ReadBackDelay(int attempts)
    {
        var minutes = Math.Pow(2, Math.Clamp(attempts, 0, 16));
        return TimeSpan.FromMinutes(Math.Min(minutes, 360));
    }
}
