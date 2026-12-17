using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Identifiers;
using Eolent.Kernel.Persistence;
using Eolent.Kernel.Settings;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>A unit of work that counts its commits and runs a hook at each (to see what was committed when).</summary>
internal sealed class TestUnit : IUnitOfWork
{
    public int Commits { get; private set; }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

/// <summary>UUIDv7 ids.</summary>
internal sealed class TestIds : IIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7();
}

/// <summary>A clock the test sets.</summary>
internal sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Settings with the manifest's defaults.</summary>
internal sealed class TestSettings : ISettings
{
    public Dictionary<string, object> Values { get; } = new(StringComparer.Ordinal) { [OctoSettings.AvailabilityDays] = 14, [OctoSettings.TestMode] = true };

    public Task<T> GetAsync<T>(string name, SettingContext? context, CancellationToken cancellationToken) => Task.FromResult((T)Values[name]);

    Task<T?> ISettings.GetAtLevelAsync<T>(string name, SettingLevel level, SettingContext? context, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<string?> GetStringAtLevelAsync(string name, SettingLevel level, SettingContext? context, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task SetAsync(string name, SettingLevel level, object value, SettingContext? context, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task RemoveAsync(string name, SettingLevel level, SettingContext? context, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<SettingState> GetStateAsync(string name, SettingLevel level, SettingContext? context, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>A supplier whose answers each test scripts; it keeps every call by name.</summary>
internal sealed class FakeSupplier : ISupplierClient
{
    public List<string> Calls { get; } = [];

    public List<SupplierPage<SupplierProduct>> Pages { get; } = [];

    public List<string?> Cursors { get; } = [];

    public Func<IReadOnlyList<SupplierAvailability>> Availability { get; set; } = static () => [];

    public (DateOnly First, DateOnly Last)? LastWindow { get; private set; }

    /// <summary>The answer (or failure) of the next booking call.</summary>
    public Func<string, SupplierBooking> Booking { get; set; } = static call => new SupplierBooking(null, call switch
    {
        "reserve" => "ON_HOLD",
        "confirm" => "CONFIRMED",
        "cancel" => "CANCELLED",
        _ => "ON_HOLD",
    }, "SUP-1", null);

    /// <summary>Runs at each booking call before it answers (to look at the state committed before the call).</summary>
    public Action<string>? During { get; set; }

    public SupplierBookingRequest? LastCreate { get; private set; }

    public Exception? ProductFailure { get; set; }

    public Task<SupplierPage<SupplierProduct>> GetProductsAsync(string? cursor, CancellationToken cancellationToken)
    {
        Calls.Add("products");
        Cursors.Add(cursor);
        if (ProductFailure is not null)
        {
            throw ProductFailure;
        }

        var index = cursor is null ? 0 : int.Parse(cursor, System.Globalization.CultureInfo.InvariantCulture);
        return Task.FromResult(Pages[index]);
    }

    public Task<IReadOnlyList<SupplierAvailability>> GetAvailabilityAsync(string productId, string optionId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        Calls.Add("availability");
        LastWindow = (first, last);
        return Task.FromResult(Availability());
    }

    public Task<SupplierBooking> CreateBookingAsync(SupplierBookingRequest request, CancellationToken cancellationToken)
    {
        LastCreate = request;
        return Run("reserve");
    }

    public Task<SupplierBooking> ConfirmBookingAsync(string uuid, string fullName, string emailAddress, string? resellerReference, CancellationToken cancellationToken) => Run("confirm");

    public Task<SupplierBooking> CancelBookingAsync(string uuid, string? reason, CancellationToken cancellationToken) => Run("cancel");

    public Task<SupplierBooking> ExtendBookingAsync(string uuid, CancellationToken cancellationToken) => Run("extend");

    public Task<SupplierBooking> GetBookingAsync(string uuid, CancellationToken cancellationToken) => Run("read-back");

    private Task<SupplierBooking> Run(string call)
    {
        Calls.Add(call);
        During?.Invoke(call);
        return Task.FromResult(Booking(call));
    }

    public static SupplierCallException NoAnswer() => new(SupplierFailure.NoAnswer, "NO_ANSWER", "timeout");

    public static SupplierCallException Refused(string code, int status = 400) => new(SupplierFailure.Refused, code, "refused", status);
}

/// <summary>The mirror over the generated memory stores.</summary>
internal sealed class TestMirror : IOctoMirrorStore
{
    public MemoryProductStore Products { get; } = new();

    public MemoryProductOptionStore Options { get; } = new();

    public MemoryProductUnitStore Units { get; } = new();

    public MemoryAvailabilitySlotStore Slots { get; } = new();

    public MemoryBookingStore Bookings { get; } = new();

    public MemoryBookingUnitItemStore Items { get; } = new();

    Task<IReadOnlyList<Product>> IOctoMirrorStore.ProductsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Product>>([.. Products.Rows]);

    public Task<IReadOnlyList<ProductOption>> OptionsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ProductOption>>([.. Options.Rows.Where(o => productIds.Contains(o.ProductId))]);

    public Task<IReadOnlyList<ProductUnit>> UnitsAsync(IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ProductUnit>>([.. Units.Rows.Where(u => optionIds.Contains(u.ProductOptionId))]);

    public Task<IReadOnlyList<AvailabilitySlot>> SlotsAsync(Guid optionId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<AvailabilitySlot>>([.. Slots.Rows.Where(s => s.ProductOptionId == optionId && s.LocalDate >= first && s.LocalDate <= last)]);

    public Task<IReadOnlyList<Guid>> OptionIdsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Guid>>([.. Options.Rows.Select(static o => o.Id)]);

    public Task<IReadOnlyList<Guid>> BookingsDueForReadBackAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Guid>>([.. Bookings.Rows.Where(b => b.Status == BookingStatus.Unknown && b.NextReadBackAt <= now).Select(static b => b.Id)]);

    public Task<IReadOnlyList<BookingUnitItem>> UnitItemsAsync(Guid bookingId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<BookingUnitItem>>([.. Items.Rows.Where(i => i.BookingId == bookingId)]);

    public void Add(object entity)
    {
        switch (entity)
        {
            case Product p:
                Products.Rows.Add(p);
                break;
            case ProductOption o:
                Options.Rows.Add(o);
                break;
            case ProductUnit u:
                Units.Rows.Add(u);
                break;
            case AvailabilitySlot s:
                Slots.Rows.Add(s);
                break;
            default:
                throw new NotSupportedException(entity.GetType().Name);
        }
    }

    public void Remove(object entity)
    {
        switch (entity)
        {
            case Product p:
                Products.Rows.Remove(p);
                break;
            case ProductOption o:
                Options.Rows.Remove(o);
                break;
            case ProductUnit u:
                Units.Rows.Remove(u);
                break;
            case AvailabilitySlot s:
                Slots.Rows.Remove(s);
                break;
            default:
                throw new NotSupportedException(entity.GetType().Name);
        }
    }

    /// <summary>A product with one option, one unit and one slot; answers the slot.</summary>
    public (Product Product, ProductOption Option, ProductUnit Unit, AvailabilitySlot Slot) Seed()
    {
        var product = new Product { Id = Guid.CreateVersion7(), SupplierId = "p1", Name = "Tour", TimeZone = "Europe/Prague" };
        var option = new ProductOption { Id = Guid.CreateVersion7(), ProductId = product.Id, SupplierId = "o1", Name = "Default" };
        var unit = new ProductUnit { Id = Guid.CreateVersion7(), ProductOptionId = option.Id, SupplierId = "adult", Name = "Adult", Type = "ADULT" };
        var slot = new AvailabilitySlot { Id = Guid.CreateVersion7(), ProductOptionId = option.Id, SupplierId = "2026-12-20T09:00:00+01:00", LocalDateTimeStart = "2026-12-20T09:00:00+01:00", LocalDate = new DateOnly(2026, 12, 20) };
        Products.Rows.Add(product);
        Options.Rows.Add(option);
        Units.Rows.Add(unit);
        Slots.Rows.Add(slot);
        return (product, option, unit, slot);
    }
}
