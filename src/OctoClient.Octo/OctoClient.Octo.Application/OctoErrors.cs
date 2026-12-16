using System;
using Eolent.Kernel.Errors;

namespace OctoClient.Octo.Application;

/// <summary>The module's error codes (declared in <c>module.json</c> under <c>errors</c>, with their messages in <c>i18n/en.json</c>).</summary>
public static class OctoErrors
{
    /// <summary>409: the supplier answered with an error; <c>supplierError</c> is its code.</summary>
    public const string SupplierRefused = "Octo.Supplier.Refused";

    /// <summary>409: the supplier did not answer (a timeout, a dropped connection).</summary>
    public const string SupplierNoAnswer = "Octo.Supplier.NoAnswer";

    /// <summary>409: the supplier connection is not configured (no key).</summary>
    public const string SupplierNotConfigured = "Octo.Supplier.NotConfigured";

    /// <summary>409: the booking's state does not allow the action; nothing was sent to the supplier.</summary>
    public const string BookingNotAllowed = "Octo.Booking.NotAllowed";

    /// <summary>409: a booking without unit items cannot be reserved.</summary>
    public const string BookingNoUnitItems = "Octo.Booking.NoUnitItems";

    /// <summary>409: the booking was changed by someone else while the supplier was called; read it again.</summary>
    public const string BookingChanged = "Octo.Booking.Changed";

    /// <summary>The 409 of an action the booking's state does not allow.</summary>
    public static EolentException NotAllowed(string status, string action)
        => EolentException.Of(BookingNotAllowed, 409, ("status", status), ("action", action));

    /// <summary>The 409 problem of a failed call to the supplier. Its arguments are the supplier's code and status, never a credential.</summary>
    public static EolentException From(SupplierCallException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var code = failure.Failure switch
        {
            SupplierFailure.NoAnswer => SupplierNoAnswer,
            SupplierFailure.NotConfigured => SupplierNotConfigured,
            _ => SupplierRefused,
        };
        return EolentException.Of(code, 409, ("supplierError", failure.SupplierError), ("supplierStatus", failure.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"));
    }
}
