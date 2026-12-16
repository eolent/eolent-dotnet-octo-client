using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using OctoClient.Octo.Application;
using OctoClient.Octo.Contracts;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The use cases of the Product, with the store replaced by a list in memory: the rules are tested without a database.</summary>
public sealed class ProductServiceTests
{
    private sealed class MemoryStore : IProductStore
    {
        public List<Product> Rows { get; } = [];

        public Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Rows.SingleOrDefault(r => r.Id == id));

        public Task<IReadOnlyList<Product>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Product>>([.. Rows.Where(r => ids.Contains(r.Id))]);

        public Task<IReadOnlyList<Product>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Product>>([.. Rows.Where(r => r.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit)]);

        public Task<ProductPage> ListAsync(int limit, ProductPosition? after, ProductFilter filter, CancellationToken cancellationToken)
            => Task.FromResult(new ProductPage([.. Rows.OrderByDescending(static r => r.CreatedAt).Take(limit)], Rows.Count > limit));

        public Task<int> CountAsync(ProductFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);

        public void Add(Product entity) => Rows.Add(entity);
    }

    private sealed class CountingUnit : IUnitOfWork
    {
        public int Commits { get; private set; }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            Commits++;
            return Task.CompletedTask;
        }
    }

    private sealed class Ids : IIdGenerator
    {
        public Guid NewId() => Guid.CreateVersion7();
    }

    private static CreateProduct Valid() => new("Sample", "Sample", "Sample", "Sample", "Sam", "Sample");

    private static (ProductService Service, MemoryStore Store, CountingUnit Unit) Create()
    {
        var store = new MemoryStore();
        var unit = new CountingUnit();
        return (new ProductService(store, unit, new Ids(), TimeProvider.System), store, unit);
    }

    [Fact]
    public async Task A_new_product_is_stored_and_committed_once()
    {
        var (service, store, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(created.Id, Assert.Single(store.Rows).Id);
        Assert.Equal(1, unit.Commits);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_Name_that_is_empty_is_refused_and_nothing_is_stored(string text)
    {
        var (service, store, unit) = Create();
        await Assert.ThrowsAsync<EolentValidationException>(() => service.CreateAsync(Valid() with { Name = text }, CancellationToken.None));
        Assert.Empty(store.Rows);
        Assert.Equal(0, unit.Commits);
    }

    [Fact]
    public async Task A_change_without_a_property_leaves_the_product_alone()
    {
        var (service, _, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateProduct(), CancellationToken.None);
        Assert.Equal("Sample", created.Name);
        Assert.Equal(2, unit.Commits);
    }

    [Fact]
    public async Task A_change_with_a_value_changes_the_product()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateProduct { Name = "Other" }, CancellationToken.None);
        Assert.Equal("Other", created.Name);
    }

    [Fact]
    public async Task An_optional_field_is_cleared_by_null_and_a_required_one_cannot_be()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateProduct { Cleared = new HashSet<string> { "internalName" } }, CancellationToken.None);
        Assert.Null(created.InternalName);
        await Assert.ThrowsAsync<EolentValidationException>(() => service.UpdateAsync(created, new UpdateProduct { Cleared = new HashSet<string> { "name" } }, CancellationToken.None));
    }

    [Fact]
    public async Task A_product_that_does_not_exist_is_not_found()
    {
        var (service, _, _) = Create();
        await Assert.ThrowsAsync<EolentException>(() => service.GetRequiredAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task The_lookup_for_other_modules_finds_by_id_and_by_many_ids()
    {
        var (service, _, _) = Create();
        var first = await service.CreateAsync(Valid(), CancellationToken.None);
        var second = await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(first.Id, (await service.GetAsync(first.Id, CancellationToken.None))?.Id);
        Assert.Null(await service.GetAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(2, (await service.GetManyAsync([first.Id, second.Id, Guid.NewGuid()], CancellationToken.None)).Count);
    }

    [Fact]
    public async Task The_search_of_the_list_ignores_the_case_and_is_bounded()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        var text = created.Name!;
        Assert.Single(await service.FindAsync(text.ToUpperInvariant(), 10, CancellationToken.None));
        Assert.Single(await service.FindAsync(text.ToLowerInvariant(), 10, CancellationToken.None));
        Assert.Empty(await service.FindAsync(text + "-no-such-text", 10, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", IProductLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", 0, CancellationToken.None));
    }

    [Fact]
    public async Task The_total_counts_every_row_of_the_tenant()
    {
        var (service, _, _) = Create();
        await service.CreateAsync(Valid(), CancellationToken.None);
        await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(2, await service.CountAsync(new ProductFilter(), CancellationToken.None));
    }

    [Fact]
    public async Task The_lookup_refuses_an_unbounded_request()
    {
        var (service, _, _) = Create();
        var tooMany = Enumerable.Range(0, IProductLookup.MaxItems + 1).Select(static _ => Guid.NewGuid()).ToList();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetManyAsync(tooMany, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", IProductLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", 0, CancellationToken.None));
    }
}
