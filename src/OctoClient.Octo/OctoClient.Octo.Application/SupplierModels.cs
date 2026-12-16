using System;
using System.Collections.Generic;

namespace OctoClient.Octo.Application;

/// <summary>A product as the supplier lists it (OCTO <c>GET /products</c>), in the module's own shape. Identifiers are kept as the supplier sends them, never parsed.</summary>
/// <param name="Id">The supplier's product id.</param>
/// <param name="InternalName">The supplier's name of the product.</param>
/// <param name="TimeZone">The IANA time zone of the product.</param>
/// <param name="DefaultCurrency">The default currency (with the pricing capability), or null.</param>
/// <param name="AvailabilityType">START_TIME or OPENING_HOURS.</param>
/// <param name="Options">The options of the product.</param>
public sealed record SupplierProduct(string Id, string? InternalName, string? TimeZone, string? DefaultCurrency, string? AvailabilityType, IReadOnlyList<SupplierOption> Options);

/// <summary>An option of a supplier's product.</summary>
/// <param name="Id">The supplier's option id, unique within the product only.</param>
/// <param name="InternalName">The supplier's name of the option.</param>
/// <param name="IsDefault">Whether it is the product's default option.</param>
/// <param name="Units">The units of the option.</param>
public sealed record SupplierOption(string Id, string? InternalName, bool IsDefault, IReadOnlyList<SupplierUnit> Units);

/// <summary>A unit of a supplier's option.</summary>
/// <param name="Id">The supplier's unit id, unique within the option only.</param>
/// <param name="InternalName">The supplier's name of the unit.</param>
/// <param name="Type">The OCTO unit type (ADULT, CHILD, ...).</param>
/// <param name="Reference">The supplier's reference of the unit.</param>
public sealed record SupplierUnit(string Id, string? InternalName, string? Type, string? Reference);

/// <summary>One availability of an option as the supplier answers it (OCTO <c>POST /availability</c>). The id and the local times are kept as the supplier sends them.</summary>
/// <param name="Id">The supplier's availability id (an ISO-8601 local date or date-time), the id a booking names.</param>
/// <param name="LocalDateTimeStart">The local start, with its offset.</param>
/// <param name="LocalDateTimeEnd">The local end, with its offset, or null.</param>
/// <param name="AllDay">Whether it lasts the whole day (OPENING_HOURS products).</param>
/// <param name="Available">Whether it can be booked.</param>
/// <param name="Status">AVAILABLE, LIMITED, SOLD_OUT, FREESALE or CLOSED.</param>
/// <param name="Vacancies">The places left, or null when the supplier sends none (FREESALE).</param>
/// <param name="Capacity">The capacity, or null.</param>
public sealed record SupplierAvailability(string Id, string LocalDateTimeStart, string? LocalDateTimeEnd, bool? AllDay, bool? Available, string Status, int? Vacancies, int? Capacity);

/// <summary>What <c>POST /bookings</c> sends: a reservation of the units of one availability, under the booking's own uuid.</summary>
/// <param name="Uuid">The booking's uuid, made with the draft; the supplier keys the booking on it.</param>
/// <param name="ProductId">The supplier's product id.</param>
/// <param name="OptionId">The supplier's option id.</param>
/// <param name="AvailabilityId">The supplier's availability id.</param>
/// <param name="UnitIds">The supplier's unit id of each unit item, one per traveller.</param>
/// <param name="ResellerReference">Our reference, or null.</param>
public sealed record SupplierReservation(Guid Uuid, string ProductId, string OptionId, string AvailabilityId, IReadOnlyList<string> UnitIds, string? ResellerReference);

/// <summary>A booking as the supplier answers it (OCTO <c>Booking</c>), the fields the module copies.</summary>
/// <param name="Uuid">The booking's uuid.</param>
/// <param name="Status">The supplier's status (ON_HOLD, CONFIRMED, CANCELLED, EXPIRED, ...).</param>
/// <param name="SupplierReference">The supplier's reference, or null.</param>
/// <param name="UtcExpiresAt">When a hold expires, or null.</param>
public sealed record SupplierBooking(string? Uuid, string Status, string? SupplierReference, DateTimeOffset? UtcExpiresAt);

/// <summary>How a call to the supplier failed.</summary>
public enum SupplierFailure
{
    /// <summary>The supplier answered with an error (any status that is not a success, or a body that is not OCTO).</summary>
    Refused,

    /// <summary>No answer: a timeout, a dropped or refused connection, an open circuit.</summary>
    NoAnswer,

    /// <summary>The connection is not configured: a setting the client needs has no value. Nothing was sent.</summary>
    NotConfigured,
}

/// <summary>A call to the supplier failed. The message never holds a credential.</summary>
public sealed class SupplierCallException : Exception
{
    /// <summary>Creates the exception.</summary>
    public SupplierCallException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public SupplierCallException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    public SupplierCallException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception for a failure.</summary>
    /// <param name="failure">How the call failed.</param>
    /// <param name="supplierError">The supplier's error code (OCTO <c>error</c>, with <c>errorCode</c> when it has one), or a code of ours for no answer.</param>
    /// <param name="status">The HTTP status of the supplier's answer, or null without one.</param>
    /// <param name="message">What happened, for the log and <c>lastError</c>.</param>
    /// <param name="innerException">The cause, or null.</param>
    public SupplierCallException(SupplierFailure failure, string supplierError, int? status, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Failure = failure;
        SupplierError = supplierError;
        Status = status;
    }

    /// <summary>How the call failed.</summary>
    public SupplierFailure Failure { get; }

    /// <summary>The supplier's error code, or <c>NO_ANSWER</c> / <c>NOT_CONFIGURED</c>.</summary>
    public string SupplierError { get; } = "UNKNOWN";

    /// <summary>The HTTP status of the answer, or null without one.</summary>
    public int? Status { get; }
}
