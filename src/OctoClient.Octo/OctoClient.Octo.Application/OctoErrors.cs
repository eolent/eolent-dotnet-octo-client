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
