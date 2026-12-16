using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>
/// The reads and writes of the mirror that a sync needs in bulk (all the rows of the tenant, the rows of a parent), beside the generated per-entity stores. All rows returned are tracked,
/// so the sync changes them in place and commits once through the unit of work.
/// </summary>
public interface IOctoMirrorStore
{
    /// <summary>Every product of the current tenant, tracked.</summary>
    Task<IReadOnlyList<Product>> ProductsAsync(CancellationToken cancellationToken);

    /// <summary>The options of these products, tracked.</summary>
    Task<IReadOnlyList<ProductOption>> OptionsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);

    /// <summary>The units of these options, tracked.</summary>
    Task<IReadOnlyList<ProductUnit>> UnitsAsync(IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken);

    /// <summary>The slots of one option whose local date is from <paramref name="first"/> to <paramref name="last"/>, both included, tracked.</summary>
    Task<IReadOnlyList<AvailabilitySlot>> SlotsAsync(Guid optionId, DateOnly first, DateOnly last, CancellationToken cancellationToken);

    /// <summary>The ids of every option of the current tenant (what the availability job refreshes).</summary>
    Task<IReadOnlyList<Guid>> OptionIdsAsync(CancellationToken cancellationToken);

    /// <summary>The ids of the bookings in <c>Unknown</c> whose next read-back is due at <paramref name="now"/>.</summary>
    Task<IReadOnlyList<Guid>> BookingsDueForReadBackAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The unit items of a booking.</summary>
    Task<IReadOnlyList<BookingUnitItem>> UnitItemsAsync(Guid bookingId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a new row of the mirror.</summary>
    void Add(object entity);

    /// <summary>Marks a tracked row for deletion.</summary>
    void Remove(object entity);
}
