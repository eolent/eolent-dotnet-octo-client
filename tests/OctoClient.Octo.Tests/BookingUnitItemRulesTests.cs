using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using OctoClient.Octo.Application;
using OctoClient.Octo.Contracts;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>Unit items are changed only while the booking is a draft, and only with units of the booking's option.</summary>
public sealed class BookingUnitItemRulesTests
{
    private sealed class AllExist : IBookingLookup, IProductUnitLookup
    {
        Task<BookingInfo?> IBookingLookup.GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<BookingInfo?>(new BookingInfo(id, "b"));

        Task<System.Collections.Generic.IReadOnlyList<BookingInfo>> IBookingLookup.GetManyAsync(System.Collections.Generic.IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<System.Collections.Generic.IReadOnlyList<BookingInfo>> IBookingLookup.SearchAsync(string text, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<ProductUnitInfo?> IProductUnitLookup.GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<ProductUnitInfo?>(new ProductUnitInfo(id, "u"));

        Task<System.Collections.Generic.IReadOnlyList<ProductUnitInfo>> IProductUnitLookup.GetManyAsync(System.Collections.Generic.IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<System.Collections.Generic.IReadOnlyList<ProductUnitInfo>> IProductUnitLookup.SearchAsync(string text, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static (BookingUnitItemService Service, Booking Booking, ProductUnit Unit, TestMirror Mirror) Create(string status)
    {
        var mirror = new TestMirror();
        var (_, _, unit, slot) = mirror.Seed();
        var booking = new Booking { Id = Guid.CreateVersion7(), Uuid = "u", AvailabilitySlotId = slot.Id, Status = status };
        mirror.Bookings.Rows.Add(booking);
        var lookups = new AllExist();
        var service = new BookingUnitItemService(mirror.Items, new TestUnit(), new TestIds(), TimeProvider.System, lookups, lookups, mirror.Bookings, mirror.Units, mirror.Slots);
        return (service, booking, unit, mirror);
    }

    [Fact]
    public async Task A_unit_item_of_a_draft_takes_the_units_type()
    {
        var (service, booking, unit, _) = Create(BookingStatus.Draft);
        var item = await service.CreateAsync(new CreateBookingUnitItem(null, booking.Id, unit.Id), CancellationToken.None);
        Assert.Equal("ADULT", item.UnitType);
    }

    [Theory]
    [InlineData("OnHold")]
    [InlineData("Unknown")]
    [InlineData("Confirmed")]
    public async Task A_booking_that_is_not_a_draft_takes_no_unit_item(string status)
    {
        var (service, booking, unit, mirror) = Create(status);
        var refused = await Assert.ThrowsAsync<EolentException>(() => service.CreateAsync(new CreateBookingUnitItem(null, booking.Id, unit.Id), CancellationToken.None));
        Assert.Equal((OctoErrors.NotDraft, 409), (refused.Code, refused.Status));
        Assert.Empty(mirror.Items.Rows);
    }

    [Fact]
    public async Task A_unit_of_another_option_is_refused()
    {
        var (service, booking, _, mirror) = Create(BookingStatus.Draft);
        var other = new ProductUnit { Id = Guid.CreateVersion7(), ProductOptionId = Guid.CreateVersion7(), SupplierId = "x", Name = "X" };
        mirror.Units.Rows.Add(other);
        await Assert.ThrowsAsync<EolentValidationException>(() => service.CreateAsync(new CreateBookingUnitItem(null, booking.Id, other.Id), CancellationToken.None));
    }
}
