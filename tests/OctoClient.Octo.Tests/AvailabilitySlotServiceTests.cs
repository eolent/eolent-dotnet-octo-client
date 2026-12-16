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

/// <summary>The use cases of the AvailabilitySlot, with the store replaced by a list in memory: the rules are tested without a database.</summary>
public sealed class AvailabilitySlotServiceTests
{
    private sealed class MemoryStore : IAvailabilitySlotStore
    {
        public List<AvailabilitySlot> Rows { get; } = [];

        public Task<AvailabilitySlot?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Rows.SingleOrDefault(r => r.Id == id));

        public Task<IReadOnlyList<AvailabilitySlot>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AvailabilitySlot>>([.. Rows.Where(r => ids.Contains(r.Id))]);

        public Task<IReadOnlyList<AvailabilitySlot>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AvailabilitySlot>>([.. Rows.Where(r => r.SupplierId.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit)]);

        public Task<AvailabilitySlotPage> ListAsync(int limit, AvailabilitySlotPosition? after, AvailabilitySlotFilter filter, CancellationToken cancellationToken)
            => Task.FromResult(new AvailabilitySlotPage([.. Rows.OrderByDescending(static r => r.CreatedAt).Take(limit)], Rows.Count > limit));

        public Task<int> CountAsync(AvailabilitySlotFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);

        public void Add(AvailabilitySlot entity) => Rows.Add(entity);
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

    // The ProductOption rows the tenant has: the ids of the samples, so a valid request refers to a row that exists.
    private sealed class KnownProductOptions : IProductOptionLookup
    {
        private static readonly Guid[] Known = [Guid.Parse("11111111-1111-4111-8111-111111111111"), Guid.Parse("22222222-2222-4222-8222-222222222222")];

        public Task<ProductOptionInfo?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Known.Contains(id) ? new ProductOptionInfo(id, "ProductOption") : null);

        public Task<IReadOnlyList<ProductOptionInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ProductOptionInfo>>([.. ids.Where(static id => Known.Contains(id)).Select(static id => new ProductOptionInfo(id, "ProductOption"))]);

        public Task<IReadOnlyList<ProductOptionInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ProductOptionInfo>>([]);
    }

    private static CreateAvailabilitySlot Valid() => new("Sample", Guid.Parse("11111111-1111-4111-8111-111111111111"), new DateOnly(2026, 1, 31), "Sample", "Sample", true, true, "Sample", 1, 1);

    private static (AvailabilitySlotService Service, MemoryStore Store, CountingUnit Unit) Create()
    {
        var store = new MemoryStore();
        var unit = new CountingUnit();
        return (new AvailabilitySlotService(store, unit, new Ids(), TimeProvider.System, new KnownProductOptions()), store, unit);
    }

    [Fact]
    public async Task A_new_availabilityslot_is_stored_and_committed_once()
    {
        var (service, store, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(created.Id, Assert.Single(store.Rows).Id);
        Assert.Equal(1, unit.Commits);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_SupplierId_that_is_empty_is_refused_and_nothing_is_stored(string text)
    {
        var (service, store, unit) = Create();
        await Assert.ThrowsAsync<EolentValidationException>(() => service.CreateAsync(Valid() with { SupplierId = text }, CancellationToken.None));
        Assert.Empty(store.Rows);
        Assert.Equal(0, unit.Commits);
    }

    [Fact]
    public async Task A_productOptionId_the_tenant_does_not_have_is_refused_at_its_pointer()
    {
        var (service, store, unit) = Create();
        var unknown = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var refused = await Assert.ThrowsAsync<EolentValidationException>(() => service.CreateAsync(Valid() with { ProductOptionId = unknown }, CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.Code == "Eolent.Validation.Invalid" && i.BodyPath == "/productOptionId");
        Assert.Empty(store.Rows);
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        refused = await Assert.ThrowsAsync<EolentValidationException>(() => service.UpdateAsync(created, new UpdateAvailabilitySlot { ProductOptionId = unknown }, CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/productOptionId");
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_change_without_a_property_leaves_the_availabilityslot_alone()
    {
        var (service, _, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateAvailabilitySlot(), CancellationToken.None);
        Assert.Equal("Sample", created.SupplierId);
        Assert.Equal(2, unit.Commits);
    }

    [Fact]
    public async Task A_change_with_a_value_changes_the_availabilityslot()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateAvailabilitySlot { SupplierId = "Other" }, CancellationToken.None);
        Assert.Equal("Other", created.SupplierId);
    }

    [Fact]
    public async Task An_optional_field_is_cleared_by_null_and_a_required_one_cannot_be()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateAvailabilitySlot { Cleared = new HashSet<string> { "localDateTimeEnd" } }, CancellationToken.None);
        Assert.Null(created.LocalDateTimeEnd);
        await Assert.ThrowsAsync<EolentValidationException>(() => service.UpdateAsync(created, new UpdateAvailabilitySlot { Cleared = new HashSet<string> { "supplierId" } }, CancellationToken.None));
    }

    [Fact]
    public async Task A_availabilityslot_that_does_not_exist_is_not_found()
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
        var text = created.SupplierId!;
        Assert.Single(await service.FindAsync(text.ToUpperInvariant(), 10, CancellationToken.None));
        Assert.Single(await service.FindAsync(text.ToLowerInvariant(), 10, CancellationToken.None));
        Assert.Empty(await service.FindAsync(text + "-no-such-text", 10, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", IAvailabilitySlotLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", 0, CancellationToken.None));
    }

    [Fact]
    public async Task The_total_counts_every_row_of_the_tenant()
    {
        var (service, _, _) = Create();
        await service.CreateAsync(Valid(), CancellationToken.None);
        await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(2, await service.CountAsync(new AvailabilitySlotFilter(), CancellationToken.None));
    }

    [Fact]
    public async Task The_lookup_refuses_an_unbounded_request()
    {
        var (service, _, _) = Create();
        var tooMany = Enumerable.Range(0, IAvailabilitySlotLookup.MaxItems + 1).Select(static _ => Guid.NewGuid()).ToList();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetManyAsync(tooMany, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", IAvailabilitySlotLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", 0, CancellationToken.None));
    }
}
