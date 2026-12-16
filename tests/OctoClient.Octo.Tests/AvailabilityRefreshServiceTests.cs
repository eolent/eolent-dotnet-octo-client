using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Jobs;
using Eolent.Kernel.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>
/// The availability mirror (stage OC3): the window is the product's today in its time zone and the days after it, a refresh replaces the option's slots in that window (matched on the supplier's
/// availability id), a failing supplier changes nothing, and the job refreshes every option.
/// </summary>
public sealed class AvailabilityRefreshServiceTests
{
    // 20:00 UTC on 16 December: already the 17th in Tokyo, still the 16th in Prague.
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 20, 0, 0, TimeSpan.Zero);

    private static readonly Guid Harbour = Guid.CreateVersion7();
    private static readonly Guid Evening = Guid.CreateVersion7();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Settings(int days) : ISupplierSettings
    {
        public Task<SupplierConnection> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new SupplierConnection("octo/pricing", true, days));
    }

    private sealed class MemoryMirror : IAvailabilityMirrorStore
    {
        public Dictionary<Guid, AvailabilityTarget> Targets { get; } = new()
        {
            [Harbour] = new AvailabilityTarget(Harbour, "DEFAULT", "p1", "Europe/Prague"),
            [Evening] = new AvailabilityTarget(Evening, "EVENING", "p2", "Asia/Tokyo"),
        };

        public List<AvailabilitySlot> Slots { get; } = [];

        public Task<AvailabilityTarget?> GetTargetAsync(Guid optionId, CancellationToken cancellationToken) => Task.FromResult(Targets.GetValueOrDefault(optionId));

        public Task<IReadOnlyList<Guid>> ListOptionIdsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Guid>>([.. Targets.Keys]);

        public Task<IReadOnlyList<AvailabilitySlot>> LoadWindowAsync(Guid optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AvailabilitySlot>>([.. Slots.Where(s => s.ProductOptionId == optionId && s.LocalDate >= firstDate && s.LocalDate <= lastDate)]);

        public void Add(AvailabilitySlot entity) => Slots.Add(entity);

        public void Remove(AvailabilitySlot entity) => Slots.Remove(entity);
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

    private sealed class Supplier : ISupplierClient
    {
        public List<(string ProductId, string OptionId, DateOnly From, DateOnly To)> Asked { get; } = [];

        public Func<string, IReadOnlyList<SupplierAvailability>> Answer { get; set; } = static _ => [];

        public Task<IReadOnlyList<SupplierProduct>> GetProductsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ReserveAsync(SupplierReservation reservation, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ConfirmAsync(Guid uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> CancelAsync(Guid uuid, string? reason, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ExtendAsync(Guid uuid, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> GetBookingAsync(Guid uuid, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken)
        {
            Asked.Add((productId, optionId, firstDate, lastDate));
            return Task.FromResult(Answer(optionId));
        }
    }

    private static SupplierAvailability Slot(string start, string status = "AVAILABLE", int? vacancies = 6) => new(start, start, null, false, true, status, vacancies, vacancies);

    private static (AvailabilityRefreshService Service, Supplier Supplier, MemoryMirror Mirror, CountingUnit Unit) Create(int days = 14)
    {
        var supplier = new Supplier();
        var mirror = new MemoryMirror();
        var unit = new CountingUnit();
        return (new AvailabilityRefreshService(supplier, new Settings(days), mirror, unit, new Ids(), new Clock(), NullLogger<AvailabilityRefreshService>.Instance), supplier, mirror, unit);
    }

    [Theory]
    [InlineData("Europe/Prague", 3, "2026-12-16", "2026-12-18")]
    [InlineData("Asia/Tokyo", 1, "2026-12-17", "2026-12-17")]
    [InlineData(null, 2, "2026-12-16", "2026-12-17")]
    [InlineData("Not/AZone", 1, "2026-12-16", "2026-12-16")]
    public void The_window_starts_at_the_products_today_in_its_time_zone(string? zone, int days, string first, string last)
    {
        var (from, to) = AvailabilityRefreshService.Window(zone, Now, days);

        Assert.Equal((DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(last, System.Globalization.CultureInfo.InvariantCulture)), (from, to));
    }

    [Fact]
    public async Task A_refresh_asks_for_the_suppliers_ids_and_the_window_and_keeps_every_slot()
    {
        var (service, supplier, mirror, unit) = Create();
        supplier.Answer = static _ => [Slot("2026-12-17T17:00:00+09:00"), Slot("2026-12-17T19:00:00+09:00", "FREESALE", null)];

        var count = await service.RefreshAsync(Evening, 1, CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal(("p2", "EVENING", new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 17)), Assert.Single(supplier.Asked));
        Assert.Equal(["2026-12-17T17:00:00+09:00", "2026-12-17T19:00:00+09:00"], mirror.Slots.Select(static s => s.SupplierId));
        var freesale = mirror.Slots[1];
        Assert.Equal(("FREESALE", null, new DateOnly(2026, 12, 17)), (freesale.Status, freesale.Vacancies, freesale.LocalDate));
        Assert.All(mirror.Slots, static s => Assert.Equal(Evening, s.ProductOptionId));
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task Without_days_the_window_is_the_setting()
    {
        var (service, supplier, _, _) = Create(days: 5);

        await service.RefreshAsync(Harbour, null, CancellationToken.None);

        Assert.Equal((new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 20)), (supplier.Asked[0].From, supplier.Asked[0].To));
    }

    [Fact]
    public async Task A_second_refresh_replaces_the_window_keeping_the_ids_of_slots_that_stay()
    {
        var (service, supplier, mirror, _) = Create();
        supplier.Answer = static _ => [Slot("2026-12-16T09:00:00+01:00"), Slot("2026-12-16T14:00:00+01:00")];
        await service.RefreshAsync(Harbour, 1, CancellationToken.None);
        var kept = mirror.Slots[0].Id;

        supplier.Answer = static _ => [Slot("2026-12-16T09:00:00+01:00", "LIMITED", 2), Slot("2026-12-16T16:00:00+01:00")];
        var count = await service.RefreshAsync(Harbour, 1, CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal(["2026-12-16T09:00:00+01:00", "2026-12-16T16:00:00+01:00"], mirror.Slots.Select(static s => s.SupplierId));
        Assert.Equal((kept, "LIMITED", 2), (mirror.Slots[0].Id, mirror.Slots[0].Status, mirror.Slots[0].Vacancies));
    }

    [Fact]
    public async Task Slots_outside_the_window_and_of_other_options_are_left_alone()
    {
        var (service, supplier, mirror, _) = Create();
        var yesterday = new AvailabilitySlot { Id = Guid.CreateVersion7(), ProductOptionId = Harbour, SupplierId = "2026-12-15T09:00:00+01:00", LocalDate = new DateOnly(2026, 12, 15), Status = "AVAILABLE" };
        var other = new AvailabilitySlot { Id = Guid.CreateVersion7(), ProductOptionId = Evening, SupplierId = "2026-12-16T09:00:00+01:00", LocalDate = new DateOnly(2026, 12, 16), Status = "AVAILABLE" };
        mirror.Slots.AddRange([yesterday, other]);

        // The supplier answers nothing for the window: the window empties, nothing else changes.
        var count = await service.RefreshAsync(Harbour, 1, CancellationToken.None);

        Assert.Equal(0, count);
        Assert.Equal([yesterday, other], mirror.Slots);
    }

    [Fact]
    public async Task A_slot_the_supplier_sends_outside_the_window_is_not_kept()
    {
        var (service, supplier, mirror, _) = Create();
        supplier.Answer = static _ => [Slot("2026-12-16T09:00:00+01:00"), Slot("2026-12-17T09:00:00+01:00")];

        var count = await service.RefreshAsync(Harbour, 1, CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal("2026-12-16T09:00:00+01:00", Assert.Single(mirror.Slots).SupplierId);
    }

    [Fact]
    public async Task When_the_supplier_fails_the_refresh_is_a_409_and_the_slots_stay()
    {
        var (service, supplier, mirror, unit) = Create();
        supplier.Answer = static _ => [Slot("2026-12-16T09:00:00+01:00")];
        await service.RefreshAsync(Harbour, 1, CancellationToken.None);
        var before = mirror.Slots.ToList();

        supplier.Answer = static _ => throw new SupplierCallException(SupplierFailure.Refused, "INTERNAL_SERVER_ERROR", 500, "boom");
        var problem = await Assert.ThrowsAsync<EolentException>(() => service.RefreshAsync(Harbour, 1, CancellationToken.None));

        Assert.Equal((409, OctoErrors.SupplierRefused), (problem.Status, problem.Code));
        Assert.Equal(before, mirror.Slots);
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task An_answer_that_repeats_an_availability_id_is_refused_and_writes_nothing()
    {
        var (service, supplier, mirror, unit) = Create();
        supplier.Answer = static _ => [Slot("2026-12-16T09:00:00+01:00"), Slot("2026-12-16T09:00:00+01:00")];

        var problem = await Assert.ThrowsAsync<EolentException>(() => service.RefreshAsync(Harbour, 1, CancellationToken.None));

        Assert.Equal(409, problem.Status);
        Assert.Empty(mirror.Slots);
        Assert.Equal(0, unit.Commits);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(AvailabilityRefreshService.MaxDays + 1)]
    public async Task Days_outside_one_to_the_maximum_are_refused(int days)
    {
        var (service, supplier, _, _) = Create();

        await Assert.ThrowsAsync<EolentValidationException>(() => service.RefreshAsync(Harbour, days, CancellationToken.None));
        Assert.Empty(supplier.Asked);
    }

    [Fact]
    public async Task An_unknown_option_is_not_found_and_the_supplier_is_not_called()
    {
        var (service, supplier, _, _) = Create();

        var problem = await Assert.ThrowsAsync<EolentException>(() => service.RefreshAsync(Guid.CreateVersion7(), 1, CancellationToken.None));

        Assert.Equal(404, problem.Status);
        Assert.Empty(supplier.Asked);
    }

    [Fact]
    public async Task The_job_refreshes_every_option_and_a_failing_one_does_not_stop_the_others()
    {
        var (service, supplier, mirror, _) = Create(days: 1);
        supplier.Answer = static option => option == "DEFAULT"
            ? throw new SupplierCallException(SupplierFailure.NoAnswer, "NO_ANSWER", null, "timeout")
            : [Slot("2026-12-17T17:00:00+09:00")];
        var job = new AvailabilityRefreshJob(service, NullLogger<AvailabilityRefreshJob>.Instance);
        var context = new JobContext(AvailabilityRefreshJob.Name, Guid.CreateVersion7(), Guid.CreateVersion7(), Now, JobTrigger.Schedule, 1, 1);

        var problem = await Assert.ThrowsAsync<EolentException>(() => job.RunAsync(context, CancellationToken.None));

        Assert.Equal(OctoErrors.SupplierNoAnswer, problem.Code);
        Assert.Equal(2, supplier.Asked.Count);
        Assert.Equal(Evening, Assert.Single(mirror.Slots).ProductOptionId);
    }
}
