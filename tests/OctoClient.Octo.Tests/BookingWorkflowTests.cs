using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The state machine of a booking and the rule of <c>Unknown</c> (decision 7 of the brief), over the memory stores and a scripted supplier.</summary>
public sealed class BookingWorkflowTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private sealed record Setup(BookingWorkflow Workflow, FakeSupplier Supplier, TestMirror Mirror, TestUnit Unit, TestClock Clock, Booking Booking);

    private static Setup Create(string status)
    {
        var mirror = new TestMirror();
        var (_, _, unit, slot) = mirror.Seed();
        var booking = new Booking { Id = Guid.CreateVersion7(), Uuid = Guid.CreateVersion7().ToString(), AvailabilitySlotId = slot.Id, Status = status };
        mirror.Bookings.Rows.Add(booking);
        mirror.Items.Rows.Add(new BookingUnitItem { Id = Guid.CreateVersion7(), BookingId = booking.Id, ProductUnitId = unit.Id });
        var supplier = new FakeSupplier();
        var work = new TestUnit();
        var clock = new TestClock(Now);
        var workflow = new BookingWorkflow(mirror, mirror.Slots, mirror.Options, mirror.Products, mirror.Units, supplier, work, clock);
        return new Setup(workflow, supplier, mirror, work, clock, booking);
    }

    private static Task<Booking> Run(Setup s, BookingAction action) => action switch
    {
        BookingAction.Reserve => s.Workflow.ReserveAsync(s.Booking, CancellationToken.None),
        BookingAction.Confirm => s.Workflow.ConfirmAsync(s.Booking, "Jane Doe", "jane@example.test", CancellationToken.None),
        BookingAction.Cancel => s.Workflow.CancelAsync(s.Booking, "no", CancellationToken.None),
        BookingAction.Extend => s.Workflow.ExtendAsync(s.Booking, CancellationToken.None),
        BookingAction.ReadBack => s.Workflow.ReadBackAsync(s.Booking, CancellationToken.None),
        _ => s.Workflow.MarkFailedAsync(s.Booking, CancellationToken.None),
    };

    [Theory]
    [InlineData("Draft", "Reserve")]
    [InlineData("OnHold", "Confirm,Cancel,Extend,ReadBack")]
    [InlineData("Confirmed", "Cancel,ReadBack")]
    [InlineData("Cancelled", "ReadBack")]
    [InlineData("Expired", "ReadBack")]
    [InlineData("Failed", "")]
    [InlineData("Unknown", "ReadBack,MarkFailed")]
    public void Each_state_allows_only_its_actions(string status, string allowed)
    {
        Assert.Equal(allowed, string.Join(',', BookingStateMachine.ActionsOf(status)));
        foreach (var action in Enum.GetValues<BookingAction>())
        {
            Assert.Equal(allowed.Split(',').Contains(action.ToString()), BookingStateMachine.Allows(status, action));
        }
    }

    [Theory]
    [InlineData("ON_HOLD", "OnHold")]
    [InlineData("CONFIRMED", "Confirmed")]
    [InlineData("PENDING", "Confirmed")]
    [InlineData("CANCELLED", "Cancelled")]
    [InlineData("EXPIRED", "Expired")]
    [InlineData("REJECTED", "Failed")]
    [InlineData(null, "Draft")]
    public void The_suppliers_status_maps_to_ours(string? supplier, string ours)
        => Assert.Equal(ours, BookingStateMachine.FromSupplier(supplier, "Draft"));

    [Fact]
    public void The_read_back_delay_grows_and_is_bounded()
    {
        Assert.True(BookingStateMachine.ReadBackDelay(1) > BookingStateMachine.ReadBackDelay(0));
        Assert.True(BookingStateMachine.ReadBackDelay(3) > BookingStateMachine.ReadBackDelay(2));
        Assert.Equal(TimeSpan.FromHours(6), BookingStateMachine.ReadBackDelay(50));
    }

    [Fact]
    public async Task Reserve_sends_the_drafts_uuid_and_copies_the_answer()
    {
        var s = Create(BookingStatus.Draft);
        await Run(s, BookingAction.Reserve);
        Assert.Equal(BookingStatus.OnHold, s.Booking.Status);
        Assert.Equal("ON_HOLD", s.Booking.SupplierStatus);
        Assert.Equal("SUP-1", s.Booking.SupplierReference);
        Assert.Equal(s.Booking.Uuid, s.Supplier.LastCreate!.Uuid);
        Assert.Equal(["adult"], s.Supplier.LastCreate.UnitIds);
        Assert.Equal(("p1", "o1", "2026-12-20T09:00:00+01:00"), (s.Supplier.LastCreate.ProductId, s.Supplier.LastCreate.OptionId, s.Supplier.LastCreate.AvailabilityId));
    }

    [Fact]
    public async Task The_booking_is_committed_in_Unknown_before_the_call_and_the_outcome_after_it()
    {
        var s = Create(BookingStatus.Draft);
        string? during = null;
        var commitsBefore = -1;
        s.Supplier.During = _ => (during, commitsBefore) = (s.Booking.Status, s.Unit.Commits);
        await Run(s, BookingAction.Reserve);
        Assert.Equal(BookingStatus.Unknown, during);
        Assert.Equal(1, commitsBefore);
        Assert.Equal(2, s.Unit.Commits);
    }

    [Theory]
    [InlineData("Draft", BookingAction.Reserve)]
    [InlineData("OnHold", BookingAction.Confirm)]
    [InlineData("OnHold", BookingAction.Cancel)]
    [InlineData("OnHold", BookingAction.Extend)]
    [InlineData("Confirmed", BookingAction.Cancel)]
    public async Task A_call_without_an_answer_moves_the_booking_to_Unknown_and_schedules_a_read_back(string status, BookingAction action)
    {
        var s = Create(status);
        s.Supplier.Booking = _ => throw FakeSupplier.NoAnswer();
        var booking = await Run(s, action);
        Assert.Equal(BookingStatus.Unknown, booking.Status);
        Assert.Equal(Now + BookingStateMachine.ReadBackDelay(0), booking.NextReadBackAt);
        Assert.StartsWith("NO_ANSWER", booking.LastError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BookingAction.Reserve)]
    [InlineData(BookingAction.Confirm)]
    [InlineData(BookingAction.Cancel)]
    [InlineData(BookingAction.Extend)]
    public async Task A_booking_in_Unknown_refuses_every_action_but_read_back_and_mark_failed_without_calling(BookingAction action)
    {
        var s = Create(BookingStatus.Unknown);
        var refused = await Assert.ThrowsAsync<EolentException>(() => Run(s, action));
        Assert.Equal((OctoErrors.ActionNotAllowed, 409), (refused.Code, refused.Status));
        Assert.Empty(s.Supplier.Calls);
        Assert.Equal(BookingStatus.Unknown, s.Booking.Status);
    }

    [Fact]
    public async Task A_booking_in_Unknown_never_sends_POST_bookings_again()
    {
        var s = Create(BookingStatus.Draft);
        s.Supplier.Booking = _ => throw FakeSupplier.NoAnswer();
        await Run(s, BookingAction.Reserve);
        await Assert.ThrowsAsync<EolentException>(() => Run(s, BookingAction.Reserve));
        Assert.Equal(1, s.Supplier.Calls.Count(static c => c == "reserve"));
    }

    [Fact]
    public async Task A_read_back_in_Unknown_copies_the_suppliers_state()
    {
        var s = Create(BookingStatus.Unknown);
        s.Supplier.Booking = _ => new SupplierBooking(null, "CONFIRMED", "SUP-9", null);
        await Run(s, BookingAction.ReadBack);
        Assert.Equal((BookingStatus.Confirmed, "CONFIRMED", "SUP-9"), (s.Booking.Status, s.Booking.SupplierStatus, s.Booking.SupplierReference));
        Assert.Null(s.Booking.NextReadBackAt);
        Assert.Null(s.Booking.LastError);
    }

    [Theory]
    [InlineData("INVALID_BOOKING_UUID", 400)]
    [InlineData("NOT_FOUND", 404)]
    public async Task A_read_back_in_Unknown_of_a_booking_the_supplier_does_not_have_moves_it_back_to_Draft(string code, int status)
    {
        var s = Create(BookingStatus.Unknown);
        s.Supplier.Booking = _ => throw FakeSupplier.Refused(code, status);
        await Run(s, BookingAction.ReadBack);
        Assert.Equal(BookingStatus.Draft, s.Booking.Status);

        // And the draft may be reserved again, with the same uuid.
        var uuid = s.Booking.Uuid;
        s.Supplier.Booking = _ => new SupplierBooking(uuid, "ON_HOLD", null, null);
        await Run(s, BookingAction.Reserve);
        Assert.Equal(uuid, s.Supplier.LastCreate!.Uuid);
    }

    [Fact]
    public async Task Any_other_error_of_a_read_back_keeps_Unknown_answers_409_and_waits_longer()
    {
        var s = Create(BookingStatus.Unknown);
        s.Booking.ReadBackAttempts = 2;
        s.Supplier.Booking = _ => throw FakeSupplier.Refused("INTERNAL_SERVER_ERROR", 500);
        var refused = await Assert.ThrowsAsync<EolentException>(() => Run(s, BookingAction.ReadBack));
        Assert.Equal(OctoErrors.SupplierFailed, refused.Code);
        Assert.Equal(BookingStatus.Unknown, s.Booking.Status);
        Assert.Equal(3, s.Booking.ReadBackAttempts);
        Assert.Equal(Now + BookingStateMachine.ReadBackDelay(3), s.Booking.NextReadBackAt);
        Assert.StartsWith("INTERNAL_SERVER_ERROR", s.Booking.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_back_in_Unknown_without_an_answer_keeps_Unknown()
    {
        var s = Create(BookingStatus.Unknown);
        s.Booking.ReadBackAttempts = 0;
        s.Supplier.Booking = _ => throw FakeSupplier.NoAnswer();
        var booking = await Run(s, BookingAction.ReadBack);
        Assert.Equal(BookingStatus.Unknown, booking.Status);
        Assert.Equal(1, booking.ReadBackAttempts);
    }

    [Fact]
    public async Task A_refusal_keeps_the_state_and_records_the_suppliers_code()
    {
        var s = Create(BookingStatus.OnHold);
        s.Supplier.Booking = _ => throw FakeSupplier.Refused("INVALID_BOOKING_UUID");
        var refused = await Assert.ThrowsAsync<EolentException>(() => Run(s, BookingAction.Confirm));
        Assert.Equal((OctoErrors.SupplierFailed, 409), (refused.Code, refused.Status));
        Assert.Equal("INVALID_BOOKING_UUID", refused.Arguments["code"]);
        Assert.Equal(BookingStatus.OnHold, s.Booking.Status);
        Assert.StartsWith("INVALID_BOOKING_UUID", s.Booking.LastError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Draft", BookingAction.Confirm)]
    [InlineData("Draft", BookingAction.Cancel)]
    [InlineData("OnHold", BookingAction.Reserve)]
    [InlineData("Confirmed", BookingAction.Extend)]
    [InlineData("Draft", BookingAction.MarkFailed)]
    [InlineData("Failed", BookingAction.ReadBack)]
    public async Task An_action_the_state_does_not_allow_is_409_without_a_call(string status, BookingAction action)
    {
        var s = Create(status);
        var refused = await Assert.ThrowsAsync<EolentException>(() => Run(s, action));
        Assert.Equal(409, refused.Status);
        Assert.Empty(s.Supplier.Calls);
        Assert.Equal(0, s.Unit.Commits);
    }

    [Fact]
    public async Task Mark_failed_ends_Unknown_without_a_call()
    {
        var s = Create(BookingStatus.Unknown);
        await Run(s, BookingAction.MarkFailed);
        Assert.Equal(BookingStatus.Failed, s.Booking.Status);
        Assert.Empty(s.Supplier.Calls);
    }

    [Fact]
    public async Task Confirm_keeps_the_contact_and_cancel_and_extend_copy_the_answer()
    {
        var s = Create(BookingStatus.OnHold);
        await Run(s, BookingAction.Extend);
        Assert.Equal(BookingStatus.OnHold, s.Booking.Status);
        await Run(s, BookingAction.Confirm);
        Assert.Equal((BookingStatus.Confirmed, "Jane Doe"), (s.Booking.Status, s.Booking.ContactFullName));
        await Run(s, BookingAction.Cancel);
        Assert.Equal(BookingStatus.Cancelled, s.Booking.Status);
    }

    [Fact]
    public async Task The_scheduled_read_back_reads_only_bookings_in_Unknown_that_are_due()
    {
        var s = Create(BookingStatus.Unknown);
        s.Booking.NextReadBackAt = Now.AddMinutes(5);
        s.Supplier.Booking = _ => new SupplierBooking(null, "ON_HOLD", null, null);
        var job = new BookingsReadBackJob(s.Mirror, s.Mirror.Bookings, s.Workflow, s.Clock);
        await job.RunAsync(JobContexts.Of(BookingsReadBackJob.Name), CancellationToken.None);
        Assert.Empty(s.Supplier.Calls);

        s.Clock.Now = Now.AddMinutes(6);
        await job.RunAsync(JobContexts.Of(BookingsReadBackJob.Name), CancellationToken.None);
        Assert.Equal(["read-back"], s.Supplier.Calls);
        Assert.Equal(BookingStatus.OnHold, s.Booking.Status);
    }

    [Fact]
    public async Task The_scheduled_read_back_survives_a_refusal()
    {
        var s = Create(BookingStatus.Unknown);
        s.Booking.NextReadBackAt = Now;
        s.Supplier.Booking = _ => throw FakeSupplier.Refused("INTERNAL_SERVER_ERROR", 500);
        var job = new BookingsReadBackJob(s.Mirror, s.Mirror.Bookings, s.Workflow, s.Clock);
        await job.RunAsync(JobContexts.Of(BookingsReadBackJob.Name), CancellationToken.None);
        Assert.Equal(BookingStatus.Unknown, s.Booking.Status);
        Assert.True(s.Booking.NextReadBackAt > Now);
    }
}
