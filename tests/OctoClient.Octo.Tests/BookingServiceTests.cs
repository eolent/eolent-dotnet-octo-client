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

/// <summary>The use cases of the Booking, with the store replaced by the list in memory of <see cref="MemoryBookingStore"/>: the rules are tested without a database.</summary>
public sealed class BookingServiceTests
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

    // The AvailabilitySlot rows the tenant has: the ids of the samples, so a valid request refers to a row that exists.
    private sealed class KnownAvailabilitySlots : IAvailabilitySlotLookup
    {
        private static readonly Guid[] Known = [Guid.Parse("11111111-1111-4111-8111-111111111111"), Guid.Parse("22222222-2222-4222-8222-222222222222")];

        public Task<AvailabilitySlotInfo?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Known.Contains(id) ? new AvailabilitySlotInfo(id, "AvailabilitySlot") : null);

        public Task<IReadOnlyList<AvailabilitySlotInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AvailabilitySlotInfo>>([.. ids.Where(static id => Known.Contains(id)).Select(static id => new AvailabilitySlotInfo(id, "AvailabilitySlot"))]);

        public Task<IReadOnlyList<AvailabilitySlotInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AvailabilitySlotInfo>>([]);
    }

    private static CreateBooking Valid() => new("Sample", Guid.Parse("11111111-1111-4111-8111-111111111111"));

    private static (BookingService Service, MemoryBookingStore Store, CountingUnit Unit) Create()
    {
        var store = new MemoryBookingStore();
        var unit = new CountingUnit();
        return (new BookingService(store, unit, new Ids(), TimeProvider.System, new KnownAvailabilitySlots()), store, unit);
    }

    [Fact]
    public async Task A_new_booking_is_stored_and_committed_once()
    {
        var (service, store, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(created.Id, Assert.Single(store.Rows).Id);
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_availabilitySlotId_the_tenant_does_not_have_is_refused_at_its_pointer()
    {
        var (service, store, unit) = Create();
        var unknown = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var refused = await Assert.ThrowsAsync<EolentValidationException>(() => service.CreateAsync(Valid() with { AvailabilitySlotId = unknown }, CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.Code == "Eolent.Validation.Invalid" && i.BodyPath == "/availabilitySlotId");
        Assert.Empty(store.Rows);
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        refused = await Assert.ThrowsAsync<EolentValidationException>(() => service.UpdateAsync(created, new UpdateBooking { AvailabilitySlotId = unknown }, CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/availabilitySlotId");
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_change_without_a_property_leaves_the_booking_alone()
    {
        var (service, _, unit) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateBooking(), CancellationToken.None);
        Assert.Equal("Sample", created.ResellerReference);
        Assert.Equal(2, unit.Commits);
    }

    [Fact]
    public async Task A_change_with_a_value_changes_the_booking()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateBooking { ResellerReference = "Other" }, CancellationToken.None);
        Assert.Equal("Other", created.ResellerReference);
    }

    [Fact]
    public async Task An_optional_field_is_cleared_by_null_and_a_required_one_cannot_be()
    {
        var (service, _, _) = Create();
        var created = await service.CreateAsync(Valid(), CancellationToken.None);
        await service.UpdateAsync(created, new UpdateBooking { Cleared = new HashSet<string> { "resellerReference" } }, CancellationToken.None);
        Assert.Null(created.ResellerReference);
        await Assert.ThrowsAsync<EolentValidationException>(() => service.UpdateAsync(created, new UpdateBooking { Cleared = new HashSet<string> { "availabilitySlotId" } }, CancellationToken.None));
    }

    [Fact]
    public async Task A_booking_that_does_not_exist_is_not_found()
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
        var text = created.ResellerReference!;
        Assert.Single(await service.FindAsync(text.ToUpperInvariant(), 10, CancellationToken.None));
        Assert.Single(await service.FindAsync(text.ToLowerInvariant(), 10, CancellationToken.None));
        Assert.Empty(await service.FindAsync(text + "-no-such-text", 10, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", IBookingLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindAsync("a", 0, CancellationToken.None));
    }

    [Fact]
    public async Task The_total_counts_every_row_of_the_tenant()
    {
        var (service, _, _) = Create();
        await service.CreateAsync(Valid(), CancellationToken.None);
        await service.CreateAsync(Valid(), CancellationToken.None);
        Assert.Equal(2, await service.CountAsync(new BookingFilter(), CancellationToken.None));
    }

    [Fact]
    public async Task The_lookup_refuses_an_unbounded_request()
    {
        var (service, _, _) = Create();
        var tooMany = Enumerable.Range(0, IBookingLookup.MaxItems + 1).Select(static _ => Guid.NewGuid()).ToList();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetManyAsync(tooMany, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", IBookingLookup.MaxItems + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SearchAsync("a", 0, CancellationToken.None));
    }
}
