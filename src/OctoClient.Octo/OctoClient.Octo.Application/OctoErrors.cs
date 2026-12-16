using System;
using Eolent.Kernel.Errors;

namespace OctoClient.Octo.Application;

/// <summary>The settings of the module (module.json <c>settings</c>).</summary>
public static class OctoSettings
{
    /// <summary>The capabilities sent in <c>Octo-Capabilities</c> (may be empty).</summary>
    public const string Capabilities = "Octo.Supplier.Capabilities";

    /// <summary>Whether every request sends <c>Octo-Env: test</c>.</summary>
    public const string TestMode = "Octo.TestMode";

    /// <summary>The availability window in days.</summary>
    public const string AvailabilityDays = "Octo.AvailabilityDays";
}

/// <summary>The error codes of the module (module.json <c>errors</c>) and the exceptions that carry them.</summary>
public static class OctoErrors
{
    /// <summary>The supplier refused a call, did not answer or could not be called; the detail names its code.</summary>
    public const string SupplierFailed = "Octo.Supplier.Failed";

    /// <summary>The booking's state does not allow the action.</summary>
    public const string ActionNotAllowed = "Octo.Bookings.ActionNotAllowed";

    /// <summary>A unit item is added to a booking that is no longer a draft.</summary>
    public const string NotDraft = "Octo.BookingUnitItems.BookingNotDraft";

    /// <summary>The 409 of a failed call to the supplier, with the supplier's code and message.</summary>
    public static EolentException Supplier(SupplierCallException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return EolentException.Of(SupplierFailed, 409, ("code", failure.Code), ("message", failure.Message));
    }

    /// <summary>The 409 of an action the booking's state does not allow.</summary>
    public static EolentException NotAllowed(string action, string? status)
        => EolentException.Of(ActionNotAllowed, 409, ("action", action), ("status", status ?? string.Empty));

    /// <summary>What a booking records in <c>lastError</c> for a failed call.</summary>
    public static string LastError(SupplierCallException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var text = $"{failure.Code}: {failure.Message}";
        return text.Length <= CreateBookingValidator.LastErrorLength ? text : text[..CreateBookingValidator.LastErrorLength];
    }
}
