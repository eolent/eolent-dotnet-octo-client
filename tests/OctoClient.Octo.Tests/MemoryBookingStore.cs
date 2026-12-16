using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>
/// The store of the Booking as a list in memory, for the tests of the use cases (one per entity, shared by every test file that needs it). It is written with the entity; when the store interface
/// gets a query of its own, add it here once, or in a partial class beside this file, and no test file changes.
/// </summary>
internal sealed partial class MemoryBookingStore : IBookingStore
{
    /// <summary>The rows, as the tests see them.</summary>
    public List<Booking> Rows { get; } = [];

    /// <inheritdoc />
    public Task<Booking?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Rows.SingleOrDefault(r => r.Id == id));

    /// <inheritdoc />
    public Task<IReadOnlyList<Booking>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Booking>>([.. Rows.Where(r => ids.Contains(r.Id))]);

    /// <inheritdoc />
    public Task<IReadOnlyList<Booking>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Booking>>([.. Rows.Where(r => r.ResellerReference is not null && r.ResellerReference.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit)]);

    /// <inheritdoc />
    public Task<BookingPage> ListAsync(int limit, BookingPosition? after, BookingFilter filter, CancellationToken cancellationToken)
        => Task.FromResult(new BookingPage([.. Rows.OrderByDescending(static r => r.CreatedAt).Take(limit)], Rows.Count > limit));

    /// <inheritdoc />
    public Task<int> CountAsync(BookingFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);

    /// <inheritdoc />
    public void Add(Booking entity) => Rows.Add(entity);
}
