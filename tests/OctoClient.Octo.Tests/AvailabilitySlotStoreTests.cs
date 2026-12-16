using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Data;
using Eolent.Kernel.Tenants;
using Microsoft.EntityFrameworkCore;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;
using OctoClient.Octo.Infrastructure;

namespace OctoClient.Octo.Tests;

/// <summary>The store over the data layer, on the in-memory provider: tenant isolation and keyset paging. What the database itself enforces is tested on a real database in the repository's data tests.</summary>
public sealed class AvailabilitySlotStoreTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000002");

    private sealed class TestContext(DbContextOptions<TestContext> options, ITenantContext tenant, IEnumerable<IModuleModel> models)
        : EolentDbContext(options, tenant, null, models);

    private static TestContext Create(string database)
        => new(new DbContextOptionsBuilder<TestContext>().UseInMemoryDatabase(database).Options, new AmbientTenantContext(), [new AvailabilitySlotModel()]);

    private static async Task AddAsync(string database, Guid tenant, string text, DateTimeOffset at)
    {
        using var scope = AmbientTenantContext.Use(tenant);
        await using var context = Create(database);
        var store = new EfAvailabilitySlotStore(context);
        store.Add(new AvailabilitySlot { Id = Guid.CreateVersion7(), LocalDateTimeStart = text, CreatedAt = at, UpdatedAt = at });
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task A_tenant_sees_only_its_own_rows_and_the_data_layer_stamps_the_tenant_and_the_version()
    {
        var database = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        await AddAsync(database, TenantA, "Alpha", now);
        await AddAsync(database, TenantB, "Beta", now);

        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var found = Assert.Single(await new EfAvailabilitySlotStore(context).SearchAsync(string.Empty, 10, CancellationToken.None));
        Assert.Equal("Alpha", found.LocalDateTimeStart);
        Assert.Equal(TenantA, found.TenantId);
        Assert.False(string.IsNullOrEmpty(found.Version));
        Assert.Null(await new EfAvailabilitySlotStore(context).GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task A_list_is_newest_first_and_a_position_continues_after_the_last_item()
    {
        var database = Guid.NewGuid().ToString();
        var start = DateTimeOffset.UtcNow;
        for (var i = 0; i < 5; i++)
        {
            await AddAsync(database, TenantA, $"Item {i}", start.AddMinutes(i));
        }

        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var store = new EfAvailabilitySlotStore(context);
        var first = await store.ListAsync(2, null, new AvailabilitySlotFilter(), CancellationToken.None);
        Assert.Equal(["Item 4", "Item 3"], first.Items.Select(static e => e.LocalDateTimeStart));
        Assert.True(first.HasMore);
        var last = first.Items[^1];
        var second = await store.ListAsync(2, new AvailabilitySlotPosition(last.CreatedAt, last.Id), new AvailabilitySlotFilter(), CancellationToken.None);
        Assert.Equal(["Item 2", "Item 1"], second.Items.Select(static e => e.LocalDateTimeStart));
        var third = await store.ListAsync(2, new AvailabilitySlotPosition(second.Items[^1].CreatedAt, second.Items[^1].Id), new AvailabilitySlotFilter(), CancellationToken.None);
        Assert.Equal(["Item 0"], third.Items.Select(static e => e.LocalDateTimeStart));
        Assert.False(third.HasMore);
    }

    [Fact]
    public async Task A_search_ignores_the_case_orders_by_the_name_and_stops_at_the_limit()
    {
        var database = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        await AddAsync(database, TenantA, "ticket 2", now);
        await AddAsync(database, TenantA, "Ticket 1", now.AddMinutes(1));
        await AddAsync(database, TenantA, "Other", now.AddMinutes(2));
        await AddAsync(database, TenantB, "Ticket 3", now);

        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var store = new EfAvailabilitySlotStore(context);
        // The names are chosen so that the order is the same whether the comparison is ordinal or by a culture: "Ticket 1" comes before "ticket 2" in both.
        Assert.Equal(["Ticket 1", "ticket 2"], (await store.SearchAsync("TICK", 10, CancellationToken.None)).Select(static e => e.LocalDateTimeStart));
        Assert.Equal(["Ticket 1"], (await store.SearchAsync("tick", 1, CancellationToken.None)).Select(static e => e.LocalDateTimeStart));
        Assert.Empty(await store.SearchAsync("nothing like it", 10, CancellationToken.None));
    }

    [Fact]
    public async Task A_filter_of_id_keeps_the_rows_of_the_tenant_with_one_of_the_ids()
    {
        var database = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        foreach (var name in new[] { "One", "Two", "Three" })
        {
            await AddAsync(database, TenantA, name, now);
        }

        await AddAsync(database, TenantB, "Other", now);
        Guid other;
        using (AmbientTenantContext.Use(TenantB))
        {
            await using var theirs = Create(database);
            other = (await theirs.Set<AvailabilitySlot>().SingleAsync()).Id;
        }

        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var store = new EfAvailabilitySlotStore(context);
        var rows = (await store.ListAsync(10, null, new AvailabilitySlotFilter(), CancellationToken.None)).Items;
        var filter = new AvailabilitySlotFilter(Id: [.. rows.Where(static e => e.LocalDateTimeStart != "Two").Select(static e => e.Id), other]);
        Assert.Equal(["One", "Three"], (await store.ListAsync(10, null, filter, CancellationToken.None)).Items.Select(static e => e.LocalDateTimeStart).Order(StringComparer.Ordinal));
        Assert.Equal(2, await store.CountAsync(filter, CancellationToken.None));
    }

    [Fact]
    public async Task A_filter_of_productOptionId_keeps_the_rows_that_hold_one_of_its_ids()
    {
        var database = Guid.NewGuid().ToString();
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var now = DateTimeOffset.UtcNow;
        using (AmbientTenantContext.Use(TenantA))
        {
            await using var setup = Create(database);
            foreach (var (name, id) in new[] { ("One", first), ("Two", second), ("Three", second) })
            {
                setup.Set<AvailabilitySlot>().Add(new AvailabilitySlot { Id = Guid.CreateVersion7(), LocalDateTimeStart = name, ProductOptionId = id, CreatedAt = now, UpdatedAt = now });
            }

            await setup.SaveChangesAsync();
        }

        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var store = new EfAvailabilitySlotStore(context);
        var filter = new AvailabilitySlotFilter(ProductOptionId: [second]);
        Assert.Equal(["Three", "Two"], (await store.ListAsync(10, null, filter, CancellationToken.None)).Items.Select(static e => e.LocalDateTimeStart).Order(StringComparer.Ordinal));
        Assert.Equal(2, await store.CountAsync(filter, CancellationToken.None));
        Assert.Equal(3, await store.CountAsync(new AvailabilitySlotFilter(), CancellationToken.None));
    }

    [Fact]
    public async Task A_row_is_found_by_its_key_in_its_tenant_only_and_removed_with_the_save()
    {
        var database = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        var parent = Guid.Parse("11111111-1111-4111-8111-111111111111");
        foreach (var tenant in new[] { TenantA, TenantB })
        {
            using var scope = AmbientTenantContext.Use(tenant);
            await using var setup = Create(database);
            setup.Set<AvailabilitySlot>().Add(new AvailabilitySlot { Id = Guid.CreateVersion7(), LocalDateTimeStart = "Alpha", SupplierId = "Sample", ProductOptionId = parent, CreatedAt = now, UpdatedAt = now });
            await setup.SaveChangesAsync();
        }

        using (AmbientTenantContext.Use(TenantA))
        {
            await using var context = Create(database);
            var store = new EfAvailabilitySlotStore(context);
            var found = await store.FindByKeyAsync(parent, "Sample", CancellationToken.None);
            Assert.NotNull(found);
            Assert.Equal(TenantA, found.TenantId);
            Assert.Null(await store.FindByKeyAsync(parent, "Other", CancellationToken.None));
            Assert.Null(await store.FindByKeyAsync(Guid.Parse("22222222-2222-4222-8222-222222222222"), "Sample", CancellationToken.None));
            await store.RemoveAsync(found, CancellationToken.None);
            await context.SaveChangesAsync();
            Assert.Null(await store.FindByKeyAsync(parent, "Sample", CancellationToken.None));
        }

        using (AmbientTenantContext.Use(TenantB))
        {
            await using var context = Create(database);
            Assert.NotNull(await new EfAvailabilitySlotStore(context).FindByKeyAsync(parent, "Sample", CancellationToken.None));
        }
    }
}
