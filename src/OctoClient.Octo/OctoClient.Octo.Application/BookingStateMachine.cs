using System;
using System.Collections.Generic;
using System.Linq;

namespace OctoClient.Octo.Application;

/// <summary>The states of a booking of ours (decision 7 of the brief).</summary>
public static class BookingStatus
{
    /// <summary>Created here, not yet sent to the supplier; unit items may be added.</summary>
    public const string Draft = "Draft";

    /// <summary>Reserved at the supplier (<c>ON_HOLD</c>) until <c>utcExpiresAt</c>.</summary>
    public const string OnHold = "OnHold";

    /// <summary>Confirmed at the supplier.</summary>
    public const string Confirmed = "Confirmed";

    /// <summary>Cancelled at the supplier.</summary>
    public const string Cancelled = "Cancelled";

    /// <summary>The hold expired at the supplier.</summary>
    public const string Expired = "Expired";

    /// <summary>Given up: marked failed by a person, or rejected by the supplier.</summary>
    public const string Failed = "Failed";

    /// <summary>A call got no answer: the supplier may or may not have done it. Only a read-back or mark-failed leaves this state.</summary>
    public const string Unknown = "Unknown";
}

/// <summary>The actions of a booking.</summary>
public enum BookingAction
{
    /// <summary><c>POST /bookings</c>.</summary>
    Reserve,

    /// <summary><c>POST /bookings/{uuid}/confirm</c>.</summary>
    Confirm,

    /// <summary><c>POST /bookings/{uuid}/cancel</c>.</summary>
    Cancel,

    /// <summary><c>POST /bookings/{uuid}/extend</c>.</summary>
    Extend,

    /// <summary><c>GET /bookings/{uuid}</c>.</summary>
    ReadBack,

    /// <summary>Gives up a booking in <c>Unknown</c>; no call to the supplier.</summary>
    MarkFailed,
}

/// <summary>Which action each state allows, and how the supplier's status maps to ours. Pure functions, tested on their own.</summary>
public static class BookingStateMachine
{
    private static readonly Dictionary<string, BookingAction[]> Allowed = new(StringComparer.Ordinal)
    {
        [BookingStatus.Draft] = [BookingAction.Reserve],
        [BookingStatus.OnHold] = [BookingAction.Confirm, BookingAction.Cancel, BookingAction.Extend, BookingAction.ReadBack],
        [BookingStatus.Confirmed] = [BookingAction.Cancel, BookingAction.ReadBack],
        [BookingStatus.Cancelled] = [BookingAction.ReadBack],
        [BookingStatus.Expired] = [BookingAction.ReadBack],
        [BookingStatus.Failed] = [],
        // A booking in Unknown never sends POST /bookings again: only a read-back or mark-failed.
        [BookingStatus.Unknown] = [BookingAction.ReadBack, BookingAction.MarkFailed],
    };

    /// <summary>Whether a booking in <paramref name="status"/> allows <paramref name="action"/>.</summary>
    public static bool Allows(string? status, BookingAction action)
        => status is not null && Allowed.TryGetValue(status, out var actions) && actions.Contains(action);

    /// <summary>The actions a booking in <paramref name="status"/> allows.</summary>
    public static IReadOnlyList<BookingAction> ActionsOf(string? status)
        => status is not null && Allowed.TryGetValue(status, out var actions) ? actions : [];

    /// <summary>Our state for the supplier's status; <paramref name="fallback"/> when the supplier sends none or one we do not know.</summary>
    public static string FromSupplier(string? supplierStatus, string fallback) => supplierStatus switch
    {
        "ON_HOLD" => BookingStatus.OnHold,
        "CONFIRMED" or "PENDING" or "REDEEMED" or "NO_SHOW" => BookingStatus.Confirmed,
        "CANCELLED" or "REBOOKED" => BookingStatus.Cancelled,
        "EXPIRED" => BookingStatus.Expired,
        "REJECTED" => BookingStatus.Failed,
        _ => fallback,
    };

    /// <summary>The wait before the next scheduled read-back of a booking in <c>Unknown</c>: one minute, doubling with each attempt, at most six hours.</summary>
    public static TimeSpan ReadBackDelay(int attempts)
    {
        var minutes = Math.Pow(2, Math.Clamp(attempts, 0, 20));
        return TimeSpan.FromMinutes(Math.Min(minutes, 360));
    }
}
