using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OctoClient.Octo.Application;

/// <summary>
/// The OCTO supplier as the module uses it (docs/integrations.md). The implementation is in the Infrastructure layer; it returns the module's own types, never the wire format, and reports every failure
/// as a <see cref="SupplierCallException" />. The base address, the key, the capabilities and the test mode come from the module's settings, read for each request.
/// </summary>
public interface ISupplierClient
{
    /// <summary>Every product of the supplier: all the pages of <c>GET /products</c>, following <c>Octo-Next-Page</c> until it is absent.</summary>
    Task<IReadOnlyList<SupplierProduct>> GetProductsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The availability of one option on the local dates <paramref name="firstDate" /> to <paramref name="lastDate" /> (both included, in the product's time zone): OCTO <c>POST /availability</c> with
    /// <c>localDateStart</c> and <c>localDateEnd</c>. A query that changes nothing, so it is repeated after a transient failure like a GET.
    /// </summary>
    /// <param name="productId">The supplier's product id.</param>
    /// <param name="optionId">The supplier's option id.</param>
    /// <param name="firstDate">The first local date.</param>
    /// <param name="lastDate">The last local date.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken);

    /// <summary>OCTO <c>POST /bookings</c>: the supplier holds the units. <b>Never repeated automatically</b>: a lost answer is a <see cref="SupplierFailure.NoAnswer" /> for the caller to resolve by a read-back.</summary>
    Task<SupplierBooking> ReserveAsync(SupplierReservation reservation, CancellationToken cancellationToken);

    /// <summary>OCTO <c>POST /bookings/{uuid}/confirm</c> with the contact. Never repeated automatically.</summary>
    Task<SupplierBooking> ConfirmAsync(Guid uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken);

    /// <summary>OCTO <c>POST /bookings/{uuid}/cancel</c>. Never repeated automatically.</summary>
    Task<SupplierBooking> CancelAsync(Guid uuid, string? reason, CancellationToken cancellationToken);

    /// <summary>OCTO <c>POST /bookings/{uuid}/extend</c>. Never repeated automatically.</summary>
    Task<SupplierBooking> ExtendAsync(Guid uuid, CancellationToken cancellationToken);

    /// <summary>OCTO <c>GET /bookings/{uuid}</c>: what the supplier holds. A query, repeated after a transient failure like every GET.</summary>
    Task<SupplierBooking> GetBookingAsync(Guid uuid, CancellationToken cancellationToken);
}
