using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Jobs;
using OctoClient.Octo.Application;

namespace OctoClient.Octo.Tests;

/// <summary>What a test passes as the scheduler's context.</summary>
internal static class JobContexts
{
    public static JobContext Of(string name) => new(name, Guid.CreateVersion7(), Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001"), DateTimeOffset.UtcNow, JobTrigger.Manual, 1, 3);
}

/// <summary>The product sync and the availability refresh over the memory stores and a scripted supplier.</summary>
public sealed class MirrorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 23, 30, 0, TimeSpan.Zero);

    private static SupplierProduct ProductOf(string id, string name = "Tour", params string[] units)
        => new(id, name, "Europe/Prague", "EUR", [new SupplierOption(id + "-o", "Default", true, [.. units.Select(static u => new SupplierUnit(u, u, "ADULT"))])]);

    private static (ProductSync Sync, FakeSupplier Supplier, TestMirror Mirror) Sync()
    {
        var mirror = new TestMirror();
        var supplier = new FakeSupplier();
        return (new ProductSync(supplier, mirror, new TestUnit(), new TestIds(), new TestClock(Now)), supplier, mirror);
    }

    [Fact]
    public async Task The_sync_reads_every_page_and_adds_products_with_options_and_units()
    {
        var (sync, supplier, mirror) = Sync();
        supplier.Pages.Add(new([ProductOf("a", "A", "adult", "child")], "1"));
        supplier.Pages.Add(new([ProductOf("b", "B", "adult")], null));
        var result = await sync.SyncAsync(CancellationToken.None);
        Assert.Equal(new ProductSyncResult(2, 0, 0), result);
        Assert.Equal([null, "1"], supplier.Cursors);
        Assert.Equal(["a", "b"], mirror.Products.Rows.Select(static p => p.SupplierId).Order());
        Assert.Equal(2, mirror.Options.Rows.Count);
        Assert.Equal(3, mirror.Units.Rows.Count);
    }

    [Fact]
    public async Task A_second_sync_updates_what_changed_and_removes_what_the_supplier_no_longer_lists()
    {
        var (sync, supplier, mirror) = Sync();
        supplier.Pages.Add(new([ProductOf("a", "A", "adult"), ProductOf("b", "B", "adult"), ProductOf("c", "C", "adult")], null));
        await sync.SyncAsync(CancellationToken.None);
        var keptId = mirror.Products.Rows.Single(static p => p.SupplierId == "a").Id;

        supplier.Pages[0] = new([ProductOf("a", "A", "adult"), ProductOf("b", "B renamed", "adult", "child"), ProductOf("d", "D")], null);
        var result = await sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new ProductSyncResult(1, 1, 1), result);
        Assert.Equal(keptId, mirror.Products.Rows.Single(static p => p.SupplierId == "a").Id);
        Assert.DoesNotContain(mirror.Products.Rows, static p => p.SupplierId == "c");
        Assert.DoesNotContain(mirror.Options.Rows, static o => o.SupplierId == "c-o");
        Assert.Equal(3, mirror.Units.Rows.Count);
    }

    [Fact]
    public async Task A_sync_whose_call_fails_answers_409_and_keeps_the_mirror()
    {
        var (sync, supplier, mirror) = Sync();
        supplier.Pages.Add(new([ProductOf("a")], null));
        await sync.SyncAsync(CancellationToken.None);
        supplier.ProductFailure = FakeSupplier.NoAnswer();
        var refused = await Assert.ThrowsAsync<EolentException>(() => sync.SyncAsync(CancellationToken.None));
        Assert.Equal((OctoErrors.SupplierFailed, 409), (refused.Code, refused.Status));
        Assert.Single(mirror.Products.Rows);
    }

    [Fact]
    public async Task A_failure_on_a_later_page_changes_nothing()
    {
        var (sync, supplier, mirror) = Sync();
        supplier.Pages.Add(new([ProductOf("a")], "1"));
        supplier.Pages.Add(new([], null));
        supplier.ProductFailure = null;
        var calls = 0;
        supplier.Pages[1] = new([ProductOf("b")], null);
        var failing = new FailingSecondPage(supplier, () => calls++);
        var failingSync = new ProductSync(failing, mirror, new TestUnit(), new TestIds(), new TestClock(Now));
        await Assert.ThrowsAsync<EolentException>(() => failingSync.SyncAsync(CancellationToken.None));
        Assert.Empty(mirror.Products.Rows);
    }

    [Fact]
    public async Task The_refresh_window_starts_today_in_the_products_time_zone_and_replaces_the_slots()
    {
        var mirror = new TestMirror();
        var (_, option, _, slot) = mirror.Seed();
        var supplier = new FakeSupplier
        {
            Availability = static () =>
            [
                new SupplierAvailability("2026-12-17T09:00:00+01:00", "2026-12-17T09:00:00+01:00", null, "AVAILABLE", 10, 20, true),
                new SupplierAvailability("2026-12-18T09:00:00+01:00", "2026-12-18T09:00:00+01:00", null, "SOLD_OUT", null, null, false),
            ],
        };
        // The seeded slot (2026-12-20) is inside the window and the supplier no longer sends it.
        var refresh = new AvailabilityRefresh(supplier, mirror, mirror.Options, mirror.Products, mirror.Slots, new TestSettings(), new TestUnit(), new TestIds(), new TestClock(Now));
        var count = await refresh.RefreshAsync(option.Id, 7, CancellationToken.None);

        Assert.Equal(2, count);
        // 23:30 UTC is already the 17th in Prague.
        Assert.Equal((new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 23)), supplier.LastWindow);
        Assert.DoesNotContain(mirror.Slots.Rows, s => s.Id == slot.Id);
        var sold = mirror.Slots.Rows.Single(static s => s.Status == "SOLD_OUT");
        Assert.Null(sold.Vacancies);
        Assert.Equal(new DateOnly(2026, 12, 18), sold.LocalDate);
    }

    [Fact]
    public async Task The_refresh_without_days_takes_the_setting_and_a_failure_keeps_the_slots()
    {
        var mirror = new TestMirror();
        var (_, option, _, _) = mirror.Seed();
        var supplier = new FakeSupplier { Availability = static () => throw FakeSupplier.Refused("INVALID_OPTION_ID") };
        var refresh = new AvailabilityRefresh(supplier, mirror, mirror.Options, mirror.Products, mirror.Slots, new TestSettings(), new TestUnit(), new TestIds(), new TestClock(Now));
        var refused = await Assert.ThrowsAsync<EolentException>(() => refresh.RefreshAsync(option.Id, null, CancellationToken.None));
        Assert.Equal(409, refused.Status);
        Assert.Equal(13, supplier.LastWindow!.Value.Last.DayNumber - supplier.LastWindow.Value.First.DayNumber);
        Assert.Single(mirror.Slots.Rows);
    }

    [Fact]
    public async Task The_jobs_run_the_sync_and_every_options_refresh()
    {
        var mirror = new TestMirror();
        var (_, option, _, _) = mirror.Seed();
        var supplier = new FakeSupplier();
        supplier.Pages.Add(new([ProductOf("p1")], null));
        var sync = new ProductSync(supplier, mirror, new TestUnit(), new TestIds(), new TestClock(Now));
        await new ProductsSyncJob(sync).RunAsync(JobContexts.Of(ProductsSyncJob.Name), CancellationToken.None);
        Assert.Equal(["products"], supplier.Calls);

        var refresh = new AvailabilityRefresh(supplier, mirror, mirror.Options, mirror.Products, mirror.Slots, new TestSettings(), new TestUnit(), new TestIds(), new TestClock(Now));
        await new AvailabilityRefreshJob(mirror, refresh).RunAsync(JobContexts.Of(AvailabilityRefreshJob.Name), CancellationToken.None);
        Assert.Equal(mirror.Options.Rows.Count, supplier.Calls.Count(static c => c == "availability"));
    }

    [Fact]
    public async Task A_failed_sync_fails_the_job_run()
    {
        var mirror = new TestMirror();
        var supplier = new FakeSupplier { ProductFailure = FakeSupplier.Refused("FORBIDDEN", 403) };
        var sync = new ProductSync(supplier, mirror, new TestUnit(), new TestIds(), new TestClock(Now));
        await Assert.ThrowsAsync<AggregateException>(() => new ProductsSyncJob(sync).RunAsync(JobContexts.Of(ProductsSyncJob.Name), CancellationToken.None));
    }

    private sealed class FailingSecondPage(FakeSupplier inner, Action counted) : ISupplierClient
    {
        public Task<SupplierPage<SupplierProduct>> GetProductsAsync(string? cursor, CancellationToken cancellationToken)
        {
            counted();
            return cursor is null ? inner.GetProductsAsync(null, cancellationToken) : throw FakeSupplier.NoAnswer();
        }

        public Task<System.Collections.Generic.IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly first, DateOnly last, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> CreateBookingAsync(SupplierBookingRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ConfirmBookingAsync(string uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> CancelBookingAsync(string uuid, string? reason, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ExtendBookingAsync(string uuid, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> GetBookingAsync(string uuid, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
