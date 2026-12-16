using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OctoClient.Octo.Application;

/// <summary>
/// The OCTO supplier as the module uses it (docs/integrations.md). The implementation is in the Infrastructure layer and returns the module's own types; every failure is a
/// <see cref="SupplierCallException"/> with its <see cref="SupplierFailure"/>. Supplier identifiers are kept as the supplier sends them, as text, and never parsed.
/// </summary>
public interface ISupplierClient
{
    /// <summary>One page of <c>GET /products</c>: the first page when <paramref name="cursor"/> is null, else the page of that cursor (the previous page's <c>Octo-Next-Page</c>).</summary>
    Task<SupplierPage<SupplierProduct>> GetProductsAsync(string? cursor, CancellationToken cancellationToken);

    /// <summary><c>POST /availability</c> for one option and the local dates from <paramref name="first"/> to <paramref name="last"/>, both included.</summary>
    Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly first, DateOnly last, CancellationToken cancellationToken);

    /// <summary><c>POST /bookings</c>: reserves (an <c>ON_HOLD</c> booking). Never retried automatically.</summary>
    Task<SupplierBooking> CreateBookingAsync(SupplierBookingRequest request, CancellationToken cancellationToken);

    /// <summary><c>POST /bookings/{uuid}/confirm</c> with the contact.</summary>
    Task<SupplierBooking> ConfirmBookingAsync(string uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken);

    /// <summary><c>POST /bookings/{uuid}/cancel</c> with an optional reason.</summary>
    Task<SupplierBooking> CancelBookingAsync(string uuid, string? reason, CancellationToken cancellationToken);

    /// <summary><c>POST /bookings/{uuid}/extend</c>.</summary>
    Task<SupplierBooking> ExtendBookingAsync(string uuid, CancellationToken cancellationToken);

    /// <summary><c>GET /bookings/{uuid}</c>.</summary>
    Task<SupplierBooking> GetBookingAsync(string uuid, CancellationToken cancellationToken);
}

/// <summary>A page of a list of the supplier.</summary>
/// <param name="Items">The records of the page.</param>
/// <param name="NextCursor">The <c>Octo-Next-Page</c> header, or null on the last page.</param>
public sealed record SupplierPage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>A product as the supplier lists it (the fields the mirror keeps).</summary>
public sealed record SupplierProduct(string Id, string Name, string? TimeZone, string? DefaultCurrency, IReadOnlyList<SupplierOption> Options);

/// <summary>An option of a product.</summary>
public sealed record SupplierOption(string Id, string Name, bool? IsDefault, IReadOnlyList<SupplierUnit> Units);

/// <summary>A unit of an option.</summary>
public sealed record SupplierUnit(string Id, string Name, string? Type);

/// <summary>One availability of an option.</summary>
/// <param name="Id">The availability id, as sent.</param>
/// <param name="LocalDateTimeStart">The start as sent, with its offset.</param>
/// <param name="LocalDateTimeEnd">The end as sent, or null.</param>
/// <param name="Status">The status (<c>AVAILABLE</c>, <c>SOLD_OUT</c> ...), or null.</param>
/// <param name="Vacancies">The vacancies, or null when the supplier sends none.</param>
/// <param name="Capacity">The capacity, or null.</param>
/// <param name="Available">Whether it can be booked, or null.</param>
public sealed record SupplierAvailability(string Id, string LocalDateTimeStart, string? LocalDateTimeEnd, string? Status, int? Vacancies, int? Capacity, bool? Available);

/// <summary>What <c>POST /bookings</c> sends.</summary>
public sealed record SupplierBookingRequest(string Uuid, string ProductId, string OptionId, string AvailabilityId, IReadOnlyList<string> UnitIds, string? ResellerReference);

/// <summary>A booking as the supplier answers it (the fields the module copies).</summary>
public sealed record SupplierBooking(string? Uuid, string? Status, string? SupplierReference, DateTimeOffset? UtcExpiresAt);

/// <summary>How a call to the supplier failed, as far as the module can tell what the supplier did.</summary>
public enum SupplierFailure
{
    /// <summary>Nothing was sent: a setting is missing or wrong, or the circuit breaker is open.</summary>
    NotSent,

    /// <summary>No answer came (a timeout, a lost connection): the supplier may have done the work.</summary>
    NoAnswer,

    /// <summary>The supplier answered with an error.</summary>
    Refused,
}

/// <summary>A call to the supplier failed. The message never holds a credential.</summary>
public sealed class SupplierCallException : Exception
{
    /// <summary>Creates the exception.</summary>
    public SupplierCallException(SupplierFailure failure, string code, string message, int? status = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Failure = failure;
        Code = code;
        Status = status;
    }

    /// <summary>Creates an exception of the kind <see cref="SupplierFailure.NoAnswer"/>.</summary>
    public SupplierCallException()
        : this(SupplierFailure.NoAnswer, "NO_ANSWER", "The supplier did not answer.")
    {
    }

    /// <summary>Creates an exception of the kind <see cref="SupplierFailure.NoAnswer"/> with a message.</summary>
    public SupplierCallException(string message)
        : this(SupplierFailure.NoAnswer, "NO_ANSWER", message)
    {
    }

    /// <summary>Creates an exception of the kind <see cref="SupplierFailure.NoAnswer"/> with a message and its cause.</summary>
    public SupplierCallException(string message, Exception innerException)
        : this(SupplierFailure.NoAnswer, "NO_ANSWER", message, null, innerException)
    {
    }

    /// <summary>How the call failed.</summary>
    public SupplierFailure Failure { get; }

    /// <summary>The supplier's error code (<c>error</c> of its answer, such as <c>INVALID_BOOKING_UUID</c>), or the module's own code for a call without an answer.</summary>
    public string Code { get; }

    /// <summary>The HTTP status of a refusal, or null.</summary>
    public int? Status { get; }

    /// <summary>Whether the supplier says it has no such booking (a read-back of a booking it never made).</summary>
    public bool IsUnknownBooking => Failure == SupplierFailure.Refused && (Status == 404 || string.Equals(Code, "INVALID_BOOKING_UUID", StringComparison.Ordinal));
}
