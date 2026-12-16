using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The stores, the unit of work, the clock and the supplier of the booking tests, in memory.</summary>
internal sealed class BookingWorld
{
    public static readonly DateTimeOffset Start = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    public BookingWorld()
    {
        Product = new Product { Id = Guid.CreateVersion7(), SupplierId = "PRODUCT-1", Name = "Harbour", CreatedAt = Start, UpdatedAt = Start };
        Option = new ProductOption { Id = Guid.CreateVersion7(), ProductId = Product.Id, SupplierId = "DEFAULT", CreatedAt = Start, UpdatedAt = Start };
        Adult = new ProductUnit { Id = Guid.CreateVersion7(), ProductOptionId = Option.Id, SupplierId = "ADULT", Type = "ADULT", CreatedAt = Start, UpdatedAt = Start };
        Child = new ProductUnit { Id = Guid.CreateVersion7(), ProductOptionId = Option.Id, SupplierId = "CHILD", Type = "CHILD", CreatedAt = Start, UpdatedAt = Start };
        Slot = new AvailabilitySlot { Id = Guid.CreateVersion7(), ProductOptionId = Option.Id, SupplierId = "2026-12-17T09:00:00+01:00", LocalDate = new DateOnly(2026, 12, 17), LocalDateTimeStart = "2026-12-17T09:00:00+01:00", Status = "AVAILABLE", CreatedAt = Start, UpdatedAt = Start };
        Products.Rows.Add(Product);
        Options.Rows.Add(Option);
        Units.Rows.Add(Adult);
        Units.Rows.Add(Child);
        Slots.Rows.Add(Slot);
    }

    public Product Product { get; }

    public ProductOption Option { get; }

    public ProductUnit Adult { get; }

    public ProductUnit Child { get; }

    public AvailabilitySlot Slot { get; }

    public BookingRows Bookings { get; } = new();

    public UnitItemRows Items { get; } = new();

    public ProductRows Products { get; } = new();

    public OptionRows Options { get; } = new();

    public UnitRows Units { get; } = new();

    public SlotRows Slots { get; } = new();

    public CountingUnit Unit { get; } = new();

    public Clock Time { get; } = new();

    public FakeSupplier Supplier { get; } = new();

    public BookingService Service() => new(Bookings, Unit, new Ids(), Time, Slots, Options, Products);

    public BookingUnitItemService ItemService() => new(Items, Unit, new Ids(), Time, Bookings, Units);

    public BookingActionService Actions() => new(Bookings, Items, Supplier, Unit, Time);

    /// <summary>A draft for the slot with an adult and a child.</summary>
    public async Task<Booking> DraftAsync(string? reference = "R-1")
    {
        var booking = await Service().CreateAsync(new CreateBooking(Slot.Id, reference), CancellationToken.None);
        await ItemService().CreateAsync(new CreateBookingUnitItem(booking.Id, Adult.Id), CancellationToken.None);
        await ItemService().CreateAsync(new CreateBookingUnitItem(booking.Id, Child.Id), CancellationToken.None);
        return booking;
    }

    /// <summary>A booking in the given state, as if it had got there through the actions.</summary>
    public async Task<Booking> InStateAsync(string status)
    {
        var booking = await DraftAsync();
        booking.Status = status;
        booking.SupplierStatus = status == BookingStatus.Draft ? null : "SOMETHING";
        return booking;
    }

    public static async Task<EolentException> RefusedAsync(Func<Task> action, string code)
    {
        var refused = await Assert.ThrowsAsync<EolentException>(action);
        Assert.Equal(409, refused.Status);
        Assert.Equal(code, refused.Code);
        return refused;
    }
}

internal abstract class MemoryRows<T>(Func<T, Guid> id)
    where T : class
{
    public List<T> Rows { get; } = [];

    public Task<T?> GetAsync(Guid key, CancellationToken cancellationToken) => Task.FromResult(Rows.SingleOrDefault(r => id(r) == key));

    public Task<IReadOnlyList<T>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<T>>([.. Rows.Where(r => ids.Contains(id(r)))]);

    public Task<IReadOnlyList<T>> SearchAsync(string text, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

    public void Add(T entity) => Rows.Add(entity);
}

internal sealed class BookingRows() : MemoryRows<Booking>(static b => b.Id), IBookingStore
{
    public Task<IReadOnlyList<Guid>> ListDueForReadBackAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Guid>>([.. Rows.Where(b => b.Status == BookingStatus.Unknown && (b.NextReadBackAt is null || b.NextReadBackAt <= now)).OrderBy(static b => b.NextReadBackAt).Take(limit).Select(static b => b.Id)]);

    public Task<BookingPage> ListAsync(int limit, BookingPosition? after, BookingFilter filter, CancellationToken cancellationToken) => Task.FromResult(new BookingPage([.. Rows.Take(limit)], Rows.Count > limit));

    public Task<int> CountAsync(BookingFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);
}

internal sealed class UnitItemRows() : MemoryRows<BookingUnitItem>(static i => i.Id), IBookingUnitItemStore
{
    public Task<IReadOnlyList<BookingUnitItem>> ListForBookingAsync(Guid bookingId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<BookingUnitItem>>([.. Rows.Where(i => i.BookingId == bookingId)]);

    public Task<BookingUnitItemPage> ListAsync(int limit, BookingUnitItemPosition? after, BookingUnitItemFilter filter, CancellationToken cancellationToken) => Task.FromResult(new BookingUnitItemPage([.. Rows.Take(limit)], Rows.Count > limit));

    public Task<int> CountAsync(BookingUnitItemFilter filter, CancellationToken cancellationToken) => Task.FromResult(Rows.Count);

    public void Remove(BookingUnitItem entity) => Rows.Remove(entity);
}

internal sealed class ProductRows() : MemoryRows<Product>(static p => p.Id), IProductStore
{
    public Task<ProductPage> ListAsync(int limit, ProductPosition? after, ProductFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> CountAsync(ProductFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class OptionRows() : MemoryRows<ProductOption>(static o => o.Id), IProductOptionStore
{
    public Task<ProductOptionPage> ListAsync(int limit, ProductOptionPosition? after, ProductOptionFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> CountAsync(ProductOptionFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class UnitRows() : MemoryRows<ProductUnit>(static u => u.Id), IProductUnitStore
{
    public Task<ProductUnitPage> ListAsync(int limit, ProductUnitPosition? after, ProductUnitFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> CountAsync(ProductUnitFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class SlotRows() : MemoryRows<AvailabilitySlot>(static s => s.Id), IAvailabilitySlotStore
{
    public Task<AvailabilitySlotPage> ListAsync(int limit, AvailabilitySlotPosition? after, AvailabilitySlotFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> CountAsync(AvailabilitySlotFilter filter, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Counts the commits, and can lose the next one to a concurrent writer.</summary>
internal sealed class CountingUnit : IUnitOfWork
{
    public int Commits { get; private set; }

    public bool LoseNextCommit { get; set; }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        if (LoseNextCommit)
        {
            LoseNextCommit = false;
            throw new ConcurrencyConflictException("lost", new InvalidOperationException("lost"));
        }

        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class Ids : IIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7();
}

internal sealed class Clock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = BookingWorld.Start;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>
/// The supplier: it answers each call with <see cref="Answer" /> (by default the status the call leads to) or throws <see cref="Failure" />; it records every call and the state of the booking at
/// the moment of the call (so a test can see that the booking was already Unknown while the call was under way, and that no transaction was open: there is none in memory, but the commit count is).
/// </summary>
internal sealed class FakeSupplier : ISupplierClient
{
    public List<string> Calls { get; } = [];

    public List<SupplierReservation> Reservations { get; } = [];

    public Func<string, SupplierBooking>? Answer { get; set; }

    public SupplierCallException? Failure { get; set; }

    public Action<string>? During { get; set; }

    public static SupplierCallException NoAnswer() => new(SupplierFailure.NoAnswer, "NO_ANSWER", null, "The supplier did not answer (TaskCanceledException).");

    public static SupplierCallException Refused(string code, int status = 400) => new(SupplierFailure.Refused, code, status, "Refused by the supplier.");

    public Task<IReadOnlyList<SupplierProduct>> GetProductsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<SupplierBooking> ReserveAsync(SupplierReservation reservation, CancellationToken cancellationToken)
    {
        Reservations.Add(reservation);
        return Call("reserve", "ON_HOLD");
    }

    public Task<SupplierBooking> ConfirmAsync(Guid uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken) => Call("confirm", "CONFIRMED");

    public Task<SupplierBooking> CancelAsync(Guid uuid, string? reason, CancellationToken cancellationToken) => Call("cancel", "CANCELLED");

    public Task<SupplierBooking> ExtendAsync(Guid uuid, CancellationToken cancellationToken) => Call("extend", "ON_HOLD");

    public Task<SupplierBooking> GetBookingAsync(Guid uuid, CancellationToken cancellationToken) => Call("read", "ON_HOLD");

    private Task<SupplierBooking> Call(string name, string status)
    {
        Calls.Add(name);
        During?.Invoke(name);
        if (Failure is { } failure)
        {
            throw failure;
        }

        var answer = Answer?.Invoke(name) ?? new SupplierBooking(null, status, "SUP-1", status == "ON_HOLD" ? BookingWorld.Start.AddMinutes(30) : null);
        return Task.FromResult(answer);
    }
}
