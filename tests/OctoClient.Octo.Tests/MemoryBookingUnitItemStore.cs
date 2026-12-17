using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>
/// The store of the BookingUnitItem as a list in memory, for the tests of the use cases (one per entity, shared by every test file that needs it). It is written with the entity; when the store interface
/// gets a query of its own, add it here once, or in a partial class beside this file, and no test file changes.
/// </summary>
internal sealed partial class MemoryBookingUnitItemStore : IBookingUnitItemStore
{
    /// <summary>The rows, as the tests see them.</summary>
    public List<BookingUnitItem> Rows { get; } = [];

    /// <inheritdoc />
    public Task<BookingUnitItem?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Rows.SingleOrDefault(r => r.Id == id));

    /// <inheritdoc />
    public Task<IReadOnlyList<BookingUnitItem>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingUnitItem>>([.. Rows.Where(r => ids.Contains(r.Id))]);

    /// <inheritdoc />
    public Task<IReadOnlyList<BookingUnitItem>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingUnitItem>>([.. Rows.Where(r => r.UnitType is not null && r.UnitType.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit)]);

    /// <inheritdoc />
    public Task<BookingUnitItemPage> ListAsync(int limit, BookingUnitItemPosition? after, BookingUnitItemFilter filter, CancellationToken cancellationToken)
        => Task.FromResult(new BookingUnitItemPage([.. Rows.OrderByDescending(static r => r.CreatedAt).Take(limit)], Rows.Count > limit));

    /// <inheritdoc />
    public Task<int> CountAsync(BookingUnitItemFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);

    /// <inheritdoc />
    public void Add(BookingUnitItem entity) => Rows.Add(entity);

    /// <inheritdoc />
    public void Remove(BookingUnitItem entity) => Rows.Remove(entity);
}
