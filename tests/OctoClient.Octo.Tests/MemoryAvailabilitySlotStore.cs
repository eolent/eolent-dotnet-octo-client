using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>
/// The store of the AvailabilitySlot as a list in memory, for the tests of the use cases (one per entity, shared by every test file that needs it). It is written with the entity; when the store interface
/// gets a query of its own, add it here once, or in a partial class beside this file, and no test file changes.
/// </summary>
internal sealed partial class MemoryAvailabilitySlotStore : IAvailabilitySlotStore
{
    /// <summary>The rows, as the tests see them.</summary>
    public List<AvailabilitySlot> Rows { get; } = [];

    /// <inheritdoc />
    public Task<AvailabilitySlot?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Rows.SingleOrDefault(r => r.Id == id));

    /// <inheritdoc />
    public Task<IReadOnlyList<AvailabilitySlot>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<AvailabilitySlot>>([.. Rows.Where(r => ids.Contains(r.Id))]);

    /// <inheritdoc />
    public Task<IReadOnlyList<AvailabilitySlot>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<AvailabilitySlot>>([.. Rows.Where(r => r.LocalDateTimeStart.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit)]);

    /// <inheritdoc />
    public Task<AvailabilitySlotPage> ListAsync(int limit, AvailabilitySlotPosition? after, AvailabilitySlotFilter filter, CancellationToken cancellationToken)
        => Task.FromResult(new AvailabilitySlotPage([.. Rows.OrderByDescending(static r => r.CreatedAt).Take(limit)], Rows.Count > limit));

    /// <inheritdoc />
    public Task<int> CountAsync(AvailabilitySlotFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);

    /// <inheritdoc />
    public Task<AvailabilitySlot?> FindByKeyAsync(Guid productOptionId, string supplierId, CancellationToken cancellationToken)
        => Task.FromResult(Rows.SingleOrDefault(r => r.ProductOptionId == productOptionId && r.SupplierId == supplierId));

    /// <inheritdoc />
    public Task RemoveAsync(AvailabilitySlot entity, CancellationToken cancellationToken)
    {
        Rows.Remove(entity);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Add(AvailabilitySlot entity) => Rows.Add(entity);
}
