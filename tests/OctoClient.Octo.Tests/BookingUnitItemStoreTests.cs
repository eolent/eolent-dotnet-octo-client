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
public sealed class BookingUnitItemStoreTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000002");

    private sealed class TestContext(DbContextOptions<TestContext> options, ITenantContext tenant, IEnumerable<IModuleModel> models)
        : EolentDbContext(options, tenant, null, models);

    private static TestContext Create(string database)
        => new(new DbContextOptionsBuilder<TestContext>().UseInMemoryDatabase(database).Options, new AmbientTenantContext(), [new BookingUnitItemModel()]);

    private static async Task AddAsync(string database, Guid tenant, string text, DateTimeOffset at)
    {
        using var scope = AmbientTenantContext.Use(tenant);
        await using var context = Create(database);
        var store = new EfBookingUnitItemStore(context);
        store.Add(new BookingUnitItem { Id = Guid.CreateVersion7(), SupplierUnitId = text, CreatedAt = at, UpdatedAt = at });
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
        var found = Assert.Single(await new EfBookingUnitItemStore(context).SearchAsync(string.Empty, 10, CancellationToken.None));
        Assert.Equal("Alpha", found.SupplierUnitId);
        Assert.Equal(TenantA, found.TenantId);
        Assert.False(string.IsNullOrEmpty(found.Version));
        Assert.Null(await new EfBookingUnitItemStore(context).GetAsync(Guid.NewGuid(), CancellationToken.None));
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
        var store = new EfBookingUnitItemStore(context);
        var first = await store.ListAsync(2, null, new BookingUnitItemFilter(), CancellationToken.None);
        Assert.Equal(["Item 4", "Item 3"], first.Items.Select(static e => e.SupplierUnitId));
        Assert.True(first.HasMore);
        var last = first.Items[^1];
        var second = await store.ListAsync(2, new BookingUnitItemPosition(last.CreatedAt, last.Id), new BookingUnitItemFilter(), CancellationToken.None);
        Assert.Equal(["Item 2", "Item 1"], second.Items.Select(static e => e.SupplierUnitId));
        var third = await store.ListAsync(2, new BookingUnitItemPosition(second.Items[^1].CreatedAt, second.Items[^1].Id), new BookingUnitItemFilter(), CancellationToken.None);
        Assert.Equal(["Item 0"], third.Items.Select(static e => e.SupplierUnitId));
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
        var store = new EfBookingUnitItemStore(context);
        // The names are chosen so that the order is the same whether the comparison is ordinal or by a culture: "Ticket 1" comes before "ticket 2" in both.
        Assert.Equal(["Ticket 1", "ticket 2"], (await store.SearchAsync("TICK", 10, CancellationToken.None)).Select(static e => e.SupplierUnitId));
        Assert.Equal(["Ticket 1"], (await store.SearchAsync("tick", 1, CancellationToken.None)).Select(static e => e.SupplierUnitId));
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
            other = (await theirs.Set<BookingUnitItem>().SingleAsync()).Id;
        }

        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var store = new EfBookingUnitItemStore(context);
        var rows = (await store.ListAsync(10, null, new BookingUnitItemFilter(), CancellationToken.None)).Items;
        var filter = new BookingUnitItemFilter(Id: [.. rows.Where(static e => e.SupplierUnitId != "Two").Select(static e => e.Id), other]);
        Assert.Equal(["One", "Three"], (await store.ListAsync(10, null, filter, CancellationToken.None)).Items.Select(static e => e.SupplierUnitId).Order(StringComparer.Ordinal));
        Assert.Equal(2, await store.CountAsync(filter, CancellationToken.None));
    }

    [Fact]
    public async Task A_filter_of_bookingId_keeps_the_rows_that_hold_one_of_its_ids()
    {
        var database = Guid.NewGuid().ToString();
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var now = DateTimeOffset.UtcNow;
        using (AmbientTenantContext.Use(TenantA))
        {
            await using var setup = Create(database);
            foreach (var (name, id) in new[] { ("One", first), ("Two", second), ("Three", second) })
            {
                setup.Set<BookingUnitItem>().Add(new BookingUnitItem { Id = Guid.CreateVersion7(), SupplierUnitId = name, BookingId = id, CreatedAt = now, UpdatedAt = now });
            }

            await setup.SaveChangesAsync();
        }

        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var store = new EfBookingUnitItemStore(context);
        var filter = new BookingUnitItemFilter(BookingId: [second]);
        Assert.Equal(["Three", "Two"], (await store.ListAsync(10, null, filter, CancellationToken.None)).Items.Select(static e => e.SupplierUnitId).Order(StringComparer.Ordinal));
        Assert.Equal(2, await store.CountAsync(filter, CancellationToken.None));
        Assert.Equal(3, await store.CountAsync(new BookingUnitItemFilter(), CancellationToken.None));
    }

    [Fact]
    public async Task A_removed_row_is_gone_after_the_save()
    {
        var database = Guid.NewGuid().ToString();
        await AddAsync(database, TenantA, "Alpha", DateTimeOffset.UtcNow);
        using var scope = AmbientTenantContext.Use(TenantA);
        await using var context = Create(database);
        var store = new EfBookingUnitItemStore(context);
        var row = Assert.Single(await store.SearchAsync(string.Empty, 10, CancellationToken.None));
        store.Remove(row);
        await context.SaveChangesAsync();
        Assert.Equal(0, await store.CountAsync(new BookingUnitItemFilter(), CancellationToken.None));
    }
}
