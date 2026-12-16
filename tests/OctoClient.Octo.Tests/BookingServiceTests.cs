using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>Brief, OC4 item 1: a booking is created as a draft for a slot; its unit items are created while it is a draft.</summary>
public sealed class BookingServiceTests
{
    [Fact]
    public async Task A_draft_is_made_for_a_slot_with_its_own_uuid_and_the_suppliers_ids_of_the_slot()
    {
        var world = new BookingWorld();
        var booking = await world.Service().CreateAsync(new CreateBooking(world.Slot.Id, "R-1"), CancellationToken.None);

        Assert.Equal(BookingStatus.Draft, booking.Status);
        Assert.NotEqual(Guid.Empty, booking.Uuid);
        Assert.NotEqual(booking.Id, booking.Uuid);
        Assert.Equal("R-1", booking.ResellerReference);
        Assert.Equal(world.Slot.Id, booking.AvailabilitySlotId);
        Assert.Equal(world.Option.Id, booking.ProductOptionId);
        Assert.Equal("2026-12-17T09:00:00+01:00", booking.AvailabilityId);
        Assert.Equal("PRODUCT-1", booking.SupplierProductId);
        Assert.Equal("DEFAULT", booking.SupplierOptionId);
        Assert.Null(booking.SupplierStatus);
        Assert.Single(world.Bookings.Rows);
        Assert.Equal(1, world.Unit.Commits);
        Assert.Empty(world.Supplier.Calls);
    }

    [Fact]
    public async Task A_slot_the_tenant_does_not_have_or_none_is_refused_at_its_pointer()
    {
        var world = new BookingWorld();
        var refused = await Assert.ThrowsAsync<EolentValidationException>(() => world.Service().CreateAsync(new CreateBooking(Guid.CreateVersion7(), null), CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/availabilitySlotId");
        refused = await Assert.ThrowsAsync<EolentValidationException>(() => world.Service().CreateAsync(new CreateBooking(null, null), CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/availabilitySlotId");
        Assert.Empty(world.Bookings.Rows);
    }

    [Fact]
    public async Task A_booking_that_does_not_exist_is_not_found()
    {
        var world = new BookingWorld();
        var missing = await Assert.ThrowsAsync<EolentException>(() => world.Service().GetRequiredAsync(Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal(404, missing.Status);
    }

    [Fact]
    public async Task The_lookup_for_other_modules_finds_by_id_and_by_many_ids()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        var service = world.Service();
        Assert.Equal(booking.Id, (await service.GetAsync(booking.Id, CancellationToken.None))!.Id);
        Assert.Null(await service.GetAsync(Guid.CreateVersion7(), CancellationToken.None));
        Assert.Single(await service.GetManyAsync([booking.Id, Guid.CreateVersion7()], CancellationToken.None));
    }

    [Fact]
    public async Task A_unit_item_copies_the_suppliers_unit_id_while_the_booking_is_a_draft()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        var items = world.Items.Rows.Where(i => i.BookingId == booking.Id).ToList();
        Assert.Equal(["ADULT", "CHILD"], items.Select(static i => i.SupplierUnitId));
        Assert.Equal([world.Adult.Id, world.Child.Id], items.Select(static i => i.ProductUnitId));
    }

    [Fact]
    public async Task A_unit_of_another_option_or_one_that_does_not_exist_is_refused_at_its_pointer()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        var other = new ProductUnit { Id = Guid.CreateVersion7(), ProductOptionId = Guid.CreateVersion7(), SupplierId = "ADULT" };
        world.Units.Rows.Add(other);
        var refused = await Assert.ThrowsAsync<EolentValidationException>(() => world.ItemService().CreateAsync(new CreateBookingUnitItem(booking.Id, other.Id), CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/productUnitId");
        refused = await Assert.ThrowsAsync<EolentValidationException>(() => world.ItemService().CreateAsync(new CreateBookingUnitItem(booking.Id, Guid.CreateVersion7()), CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/productUnitId");
        refused = await Assert.ThrowsAsync<EolentValidationException>(() => world.ItemService().CreateAsync(new CreateBookingUnitItem(Guid.CreateVersion7(), world.Adult.Id), CancellationToken.None));
        Assert.Contains(refused.Items, static i => i.BodyPath == "/bookingId");
    }

    [Theory]
    [InlineData(BookingStatus.OnHold)]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Unknown)]
    [InlineData(BookingStatus.Cancelled)]
    public async Task Unit_items_are_neither_added_nor_removed_once_the_booking_is_not_a_draft(string status)
    {
        var world = new BookingWorld();
        var booking = await world.InStateAsync(status);
        var count = world.Items.Rows.Count;
        await BookingWorld.RefusedAsync(() => world.ItemService().CreateAsync(new CreateBookingUnitItem(booking.Id, world.Adult.Id), CancellationToken.None), OctoErrors.BookingNotAllowed);
        await BookingWorld.RefusedAsync(() => world.ItemService().DeleteAsync(world.Items.Rows[0], CancellationToken.None), OctoErrors.BookingNotAllowed);
        Assert.Equal(count, world.Items.Rows.Count);
    }

    [Fact]
    public async Task A_unit_item_of_a_draft_can_be_removed()
    {
        var world = new BookingWorld();
        await world.DraftAsync();
        await world.ItemService().DeleteAsync(world.Items.Rows[0], CancellationToken.None);
        Assert.Single(world.Items.Rows);
    }
}
