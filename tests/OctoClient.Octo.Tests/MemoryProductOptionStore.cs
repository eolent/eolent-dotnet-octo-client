using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>
/// The store of the ProductOption as a list in memory, for the tests of the use cases (one per entity, shared by every test file that needs it). It is written with the entity; when the store interface
/// gets a query of its own, add it here once, or in a partial class beside this file, and no test file changes.
/// </summary>
internal sealed partial class MemoryProductOptionStore : IProductOptionStore
{
    /// <summary>The rows, as the tests see them.</summary>
    public List<ProductOption> Rows { get; } = [];

    /// <inheritdoc />
    public Task<ProductOption?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Rows.SingleOrDefault(r => r.Id == id));

    /// <inheritdoc />
    public Task<IReadOnlyList<ProductOption>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ProductOption>>([.. Rows.Where(r => ids.Contains(r.Id))]);

    /// <inheritdoc />
    public Task<IReadOnlyList<ProductOption>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ProductOption>>([.. Rows.Where(r => r.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit)]);

    /// <inheritdoc />
    public Task<ProductOptionPage> ListAsync(int limit, ProductOptionPosition? after, ProductOptionFilter filter, CancellationToken cancellationToken)
        => Task.FromResult(new ProductOptionPage([.. Rows.OrderByDescending(static r => r.CreatedAt).Take(limit)], Rows.Count > limit));

    /// <inheritdoc />
    public Task<int> CountAsync(ProductOptionFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);

    /// <inheritdoc />
    public Task<ProductOption?> FindByKeyAsync(Guid productId, string supplierId, CancellationToken cancellationToken)
        => Task.FromResult(Rows.SingleOrDefault(r => r.ProductId == productId && r.SupplierId == supplierId));

    /// <inheritdoc />
    public Task RemoveAsync(ProductOption entity, CancellationToken cancellationToken)
    {
        Rows.Remove(entity);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Add(ProductOption entity) => Rows.Add(entity);
}
