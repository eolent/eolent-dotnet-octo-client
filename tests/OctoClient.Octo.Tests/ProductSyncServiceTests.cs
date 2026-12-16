using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The product sync (stage OC2): the mirror follows the supplier's list, and a failing supplier changes nothing.</summary>
public sealed class ProductSyncServiceTests
{
    private sealed class MemoryMirror : IProductMirrorStore
    {
        public List<Product> Products { get; } = [];

        public List<ProductOption> Options { get; } = [];

        public List<ProductUnit> Units { get; } = [];

        public Task<ProductMirror> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(new ProductMirror([.. Products], [.. Options], [.. Units]));

        public void Add(Product entity) => Products.Add(entity);

        public void Add(ProductOption entity) => Options.Add(entity);

        public void Add(ProductUnit entity) => Units.Add(entity);

        public void Remove(Product entity) => Products.Remove(entity);

        public void Remove(ProductOption entity) => Options.Remove(entity);

        public void Remove(ProductUnit entity) => Units.Remove(entity);

        public List<Guid> SlotsRemovedFor { get; } = [];

        public Task RemoveSlotsAsync(IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken)
        {
            SlotsRemovedFor.AddRange(optionIds);
            return Task.CompletedTask;
        }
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
        public Func<IReadOnlyList<SupplierProduct>> Answer { get; set; } = static () => [];

        public Task<IReadOnlyList<SupplierProduct>> GetProductsAsync(CancellationToken cancellationToken) => Task.FromResult(Answer());

        public Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ReserveAsync(SupplierReservation reservation, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ConfirmAsync(Guid uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> CancelAsync(Guid uuid, string? reason, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> ExtendAsync(Guid uuid, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SupplierBooking> GetBookingAsync(Guid uuid, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static SupplierProduct Walk(string name = "Harbour walk", params SupplierOption[] options)
        => new("p1", name, "Europe/Prague", "EUR", "START_TIME", options.Length == 0 ? [new SupplierOption("DEFAULT", "Standard", true, [new SupplierUnit("ADULT", "adult", "ADULT", null), new SupplierUnit("CHILD", "child", "CHILD", null)])] : options);

    private static SupplierProduct Tour() => new("p2", "Castle tour", "Asia/Tokyo", "EUR", "START_TIME", [new SupplierOption("DEFAULT", "Morning", true, [new SupplierUnit("ADULT", "adult", "ADULT", null)])]);

    private static (ProductSyncService Sync, Supplier Supplier, MemoryMirror Mirror, CountingUnit Unit) Create()
    {
        var supplier = new Supplier();
        var mirror = new MemoryMirror();
        var unit = new CountingUnit();
        return (new ProductSyncService(supplier, mirror, unit, new Ids(), TimeProvider.System, NullLogger<ProductSyncService>.Instance), supplier, mirror, unit);
    }

    [Fact]
    public async Task A_first_sync_adds_every_product_with_its_options_and_units()
    {
        var (sync, supplier, mirror, unit) = Create();
        supplier.Answer = static () => [Walk(), Tour()];

        var result = await sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new ProductSyncResult(2, 0, 0), result);
        Assert.Equal(["p1", "p2"], mirror.Products.Select(static p => p.SupplierId));
        var walk = mirror.Products[0];
        Assert.Equal(("Harbour walk", "Europe/Prague", "EUR"), (walk.Name, walk.TimeZone, walk.DefaultCurrency));
        // Option and unit ids repeat across products: each is matched within its parent.
        Assert.Equal(2, mirror.Options.Count(static o => o.SupplierId == "DEFAULT"));
        Assert.Equal(3, mirror.Units.Count);
        Assert.All(mirror.Units, u => Assert.Contains(mirror.Options, o => o.Id == u.ProductOptionId));
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_sync_without_changes_updates_nothing_and_keeps_the_ids()
    {
        var (sync, supplier, mirror, _) = Create();
        supplier.Answer = static () => [Walk(), Tour()];
        await sync.SyncAsync(CancellationToken.None);
        var ids = mirror.Products.Select(static p => p.Id).Concat(mirror.Options.Select(static o => o.Id)).Concat(mirror.Units.Select(static u => u.Id)).ToList();

        var result = await sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new ProductSyncResult(0, 0, 0), result);
        Assert.Equal(ids, mirror.Products.Select(static p => p.Id).Concat(mirror.Options.Select(static o => o.Id)).Concat(mirror.Units.Select(static u => u.Id)));
    }

    [Fact]
    public async Task A_changed_product_option_or_unit_counts_as_an_update()
    {
        var (sync, supplier, mirror, _) = Create();
        supplier.Answer = static () => [Walk(), Tour()];
        await sync.SyncAsync(CancellationToken.None);

        supplier.Answer = static () => [Walk("Harbour walk at night"), Tour() with { Options = [new SupplierOption("DEFAULT", "Morning", true, [new SupplierUnit("ADULT", "adult", "ADULT", null), new SupplierUnit("YOUTH", "youth", "YOUTH", null)])] }];
        var result = await sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new ProductSyncResult(0, 2, 0), result);
        Assert.Equal("Harbour walk at night", mirror.Products.Single(static p => p.SupplierId == "p1").Name);
        Assert.Equal(4, mirror.Units.Count);
    }

    [Fact]
    public async Task A_product_the_supplier_no_longer_lists_is_removed_with_its_options_and_units()
    {
        var (sync, supplier, mirror, _) = Create();
        supplier.Answer = static () => [Walk(), Tour()];
        await sync.SyncAsync(CancellationToken.None);

        supplier.Answer = static () => [Tour()];
        var result = await sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new ProductSyncResult(0, 0, 1), result);
        var tour = Assert.Single(mirror.Products);
        var option = Assert.Single(mirror.Options);
        // The removed option's availability slots go with it.
        Assert.Single(mirror.SlotsRemovedFor);
        Assert.DoesNotContain(option.Id, mirror.SlotsRemovedFor);
        Assert.Equal(tour.Id, option.ProductId);
        Assert.Equal(option.Id, Assert.Single(mirror.Units).ProductOptionId);
    }

    [Fact]
    public async Task An_option_the_supplier_drops_is_removed_with_its_units()
    {
        var (sync, supplier, mirror, _) = Create();
        supplier.Answer = static () => [Walk("Harbour walk", new SupplierOption("A", "A", true, [new SupplierUnit("ADULT", "adult", "ADULT", null)]), new SupplierOption("B", "B", false, [new SupplierUnit("ADULT", "adult", "ADULT", null)]))];
        await sync.SyncAsync(CancellationToken.None);

        supplier.Answer = static () => [Walk("Harbour walk", new SupplierOption("A", "A", true, [new SupplierUnit("ADULT", "adult", "ADULT", null)]))];
        var result = await sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new ProductSyncResult(0, 1, 0), result);
        Assert.Equal("A", Assert.Single(mirror.Options).SupplierId);
        Assert.Single(mirror.Units);
    }

    [Theory]
    [InlineData(SupplierFailure.Refused, "Octo.Supplier.Refused")]
    [InlineData(SupplierFailure.NoAnswer, "Octo.Supplier.NoAnswer")]
    [InlineData(SupplierFailure.NotConfigured, "Octo.Supplier.NotConfigured")]
    public async Task A_failing_supplier_is_a_409_and_the_mirror_stays_as_it_was(SupplierFailure failure, string code)
    {
        var (sync, supplier, mirror, unit) = Create();
        supplier.Answer = static () => [Walk(), Tour()];
        await sync.SyncAsync(CancellationToken.None);

        supplier.Answer = () => throw new SupplierCallException(failure, "INTERNAL_SERVER_ERROR", 500, "down");
        var error = await Assert.ThrowsAsync<EolentException>(() => sync.SyncAsync(CancellationToken.None));

        Assert.Equal((code, 409), (error.Code, error.Status));
        Assert.Equal("INTERNAL_SERVER_ERROR", error.Arguments["supplierError"]);
        Assert.Equal(2, mirror.Products.Count);
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_list_with_a_repeated_id_is_refused_and_nothing_is_written()
    {
        var (sync, supplier, mirror, unit) = Create();
        supplier.Answer = static () => [Walk(), Walk()];

        var error = await Assert.ThrowsAsync<EolentException>(() => sync.SyncAsync(CancellationToken.None));

        Assert.Equal(409, error.Status);
        Assert.Empty(mirror.Products);
        Assert.Equal(0, unit.Commits);
    }
}
