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

namespace OctoClient.Octo.Tests;

/// <summary>The use cases of the BookingUnitItem, with the store replaced by the list in memory of <see cref="MemoryBookingUnitItemStore"/>: the rules are tested without a database.</summary>
public sealed class BookingUnitItemServiceTests
{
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

    // The Booking rows the tenant has: the ids of the samples, so a valid request refers to a row that exists.
    private sealed class KnownBookings : IBookingLookup
    {
        private static readonly Guid[] Known = [Guid.Parse("11111111-1111-4111-8111-111111111111"), Guid.Parse("22222222-2222-4222-8222-222222222222")];

        public Task<BookingInfo?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Known.Contains(id) ? new BookingInfo(id, "Booking") : null);

        public Task<IReadOnlyList<BookingInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<BookingInfo>>([.. ids.Where(static id => Known.Contains(id)).Select(static id => new BookingInfo(id, "Booking"))]);

        public Task<IReadOnlyList<BookingInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<BookingInfo>>([]);
    }

    // The ProductUnit rows the tenant has: the ids of the samples, so a valid request refers to a row that exists.
    private sealed class KnownProductUnits : IProductUnitLookup
    {
        private static readonly Guid[] Known = [Guid.Parse("11111111-1111-4111-8111-111111111111"), Guid.Parse("22222222-2222-4222-8222-222222222222")];

        public Task<ProductUnitInfo?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Known.Contains(id) ? new ProductUnitInfo(id, "ProductUnit") : null);

        public Task<IReadOnlyList<ProductUnitInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ProductUnitInfo>>([.. ids.Where(static id => Known.Contains(id)).Select(static id => new ProductUnitInfo(id, "ProductUnit"))]);

        public Task<IReadOnlyList<ProductUnitInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ProductUnitInfo>>([]);
    }

    private static CreateBookingUnitItem Valid() => new("Sample", Guid.Parse("11111111-1111-4111-8111-111111111111"), Guid.Parse("11111111-1111-4111-8111-111111111111"));

    private static (BookingUnitItemService Service, MemoryBookingUnitItemStore Store, CountingUnit Unit) Create()
    {
        var store = new MemoryBookingUnitItemStore();
        var unit = new CountingUnit();
        // The units the samples name exist; no booking row, so the draft rule does not apply here (BookingUnitItemRulesTests checks it).
        var units = new MemoryProductUnitStore();
        units.Rows.Add(new OctoClient.Octo.Domain.ProductUnit { Id = Guid.Parse("11111111-1111-4111-8111-111111111111"), SupplierId = "adult", Name = "Adult" });
        units.Rows.Add(new OctoClient.Octo.Domain.ProductUnit { Id = Guid.Parse("22222222-2222-4222-8222-222222222222"), SupplierId = "child", Name = "Child" });
        return (new BookingUnitItemService(store, unit, new Ids(), TimeProvider.System, new KnownBookings(), new KnownProductUnits(), new MemoryBookingStore(), units, new MemoryAvailabilitySlotStore()), store, unit);
    }

    [Fact]
    public async Task A_new_bookingunititem_is_stored_and_committed_once()
    {
        var (service, store, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(created.Id, Assert.Single(store.Rows).Id);
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_bookingId_the_tenant_does_not_have_is_refused_at_its_pointer()
    {
        var (service, store, unit) = Create();
        var unknown = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var refused = await Assert.ThrowsAsync<EolentValidationException>(() => service.CreateAsync(Valid() with { BookingId = unknown }, CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.Code == "Eolent.Validation.Invalid" && i.BodyPath == "/bookingId");
        Assert.Empty(store.Rows);
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        refused = await Assert.ThrowsAsync<EolentValidationException>(() => service.UpdateAsync(created, new UpdateBookingUnitItem { BookingId = unknown }, CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/bookingId");
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_change_without_a_property_leaves_the_bookingunititem_alone()
    {
        var (service, _, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateBookingUnitItem(), CancellationToken.None);
        Assert.Equal("Sample", created.UnitType);
        Assert.Equal(2, unit.Commits);
    }

    [Fact]
    public async Task A_change_with_a_value_changes_the_bookingunititem()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateBookingUnitItem { UnitType = "Other" }, CancellationToken.None);
        Assert.Equal("Other", created.UnitType);
    }

    [Fact]
    public async Task An_optional_field_is_cleared_by_null_and_a_required_one_cannot_be()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateBookingUnitItem { Cleared = new HashSet<string> { "unitType" } }, CancellationToken.None);
        Assert.Null(created.UnitType);
        await Assert.ThrowsAsync<EolentValidationException>(() => service.UpdateAsync(created, new UpdateBookingUnitItem { Cleared = new HashSet<string> { "bookingId" } }, CancellationToken.None));
    }

    [Fact]
    public async Task A_bookingunititem_that_does_not_exist_is_not_found()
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
        var text = created.UnitType!;
        Assert.Single(await service.FindAsync(text.ToUpperInvariant(), 10, CancellationToken.None));
        Assert.Single(await service.FindAsync(text.ToLowerInvariant(), 10, CancellationToken.None));
        Assert.Empty(await service.FindAsync(text + "-no-such-text", 10, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", IBookingUnitItemLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", 0, CancellationToken.None));
    }

    [Fact]
    public async Task The_total_counts_every_row_of_the_tenant()
    {
        var (service, _, _) = Create();
        await service.CreateAsync(Valid(), CancellationToken.None);
        await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(2, await service.CountAsync(new BookingUnitItemFilter(), CancellationToken.None));
    }

    [Fact]
    public async Task A_deleted_bookingunititem_is_removed_and_committed()
    {
        var (service, store, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.DeleteAsync(created, CancellationToken.None);
        Assert.Empty(store.Rows);
        Assert.Equal(2, unit.Commits);
    }

    [Fact]
    public async Task The_lookup_refuses_an_unbounded_request()
    {
        var (service, _, _) = Create();
        var tooMany = Enumerable.Range(0, IBookingUnitItemLookup.MaxItems + 1).Select(static _ => Guid.NewGuid()).ToList();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetManyAsync(tooMany, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", IBookingUnitItemLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", 0, CancellationToken.None));
    }
}
