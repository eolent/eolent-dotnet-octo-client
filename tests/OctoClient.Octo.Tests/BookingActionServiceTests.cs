using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>
/// Brief, decision 7 and OC4 items 2 to 5: the state machine of a booking, the rule of <c>Unknown</c> (a lost answer; never a second <c>POST /bookings</c>; left only by a read-back or
/// <c>mark-failed</c>), the supplier's refusals (409, <c>lastError</c>, the state stays) and the scheduled read-back.
/// </summary>
public sealed class BookingActionServiceTests
{
    private static readonly ConfirmBooking Ada = new("Ada Lovelace", "ada@example.com");

    // ---- The state machine (decision 7, OC4 item 4) ----

    [Theory]
    [InlineData(BookingStatus.Draft, BookingAction.Reserve, true)]
    [InlineData(BookingStatus.Draft, BookingAction.Confirm, false)]
    [InlineData(BookingStatus.Draft, BookingAction.Cancel, false)]
    [InlineData(BookingStatus.Draft, BookingAction.Extend, false)]
    [InlineData(BookingStatus.Draft, BookingAction.MarkFailed, false)]
    [InlineData(BookingStatus.OnHold, BookingAction.Reserve, false)]
    [InlineData(BookingStatus.OnHold, BookingAction.Confirm, true)]
    [InlineData(BookingStatus.OnHold, BookingAction.Cancel, true)]
    [InlineData(BookingStatus.OnHold, BookingAction.Extend, true)]
    [InlineData(BookingStatus.Confirmed, BookingAction.Confirm, false)]
    [InlineData(BookingStatus.Confirmed, BookingAction.Cancel, true)]
    [InlineData(BookingStatus.Confirmed, BookingAction.Extend, false)]
    [InlineData(BookingStatus.Cancelled, BookingAction.Cancel, false)]
    [InlineData(BookingStatus.Cancelled, BookingAction.Reserve, false)]
    [InlineData(BookingStatus.Expired, BookingAction.Confirm, false)]
    [InlineData(BookingStatus.Expired, BookingAction.Reserve, false)]
    [InlineData(BookingStatus.Failed, BookingAction.Reserve, false)]
    [InlineData(BookingStatus.Failed, BookingAction.MarkFailed, false)]
    [InlineData(BookingStatus.Unknown, BookingAction.Reserve, false)]
    [InlineData(BookingStatus.Unknown, BookingAction.Confirm, false)]
    [InlineData(BookingStatus.Unknown, BookingAction.Cancel, false)]
    [InlineData(BookingStatus.Unknown, BookingAction.Extend, false)]
    [InlineData(BookingStatus.Unknown, BookingAction.ReadBack, true)]
    [InlineData(BookingStatus.Unknown, BookingAction.MarkFailed, true)]
    public void The_state_machine_allows_only_its_transitions(string status, BookingAction action, bool allowed)
        => Assert.Equal(allowed, BookingStateMachine.Allows(status, action));

    [Theory]
    [InlineData("ON_HOLD", BookingStatus.OnHold)]
    [InlineData("CONFIRMED", BookingStatus.Confirmed)]
    [InlineData("PENDING", BookingStatus.Confirmed)]
    [InlineData("REDEEMED", BookingStatus.Confirmed)]
    [InlineData("CANCELLED", BookingStatus.Cancelled)]
    [InlineData("REJECTED", BookingStatus.Cancelled)]
    [InlineData("EXPIRED", BookingStatus.Expired)]
    [InlineData("SOMETHING_NEW", BookingStatus.OnHold)]
    [InlineData(null, BookingStatus.OnHold)]
    public void The_suppliers_status_maps_to_ours_and_an_unknown_one_keeps_ours(string? supplier, string ours)
        => Assert.Equal(ours, BookingStateMachine.FromSupplier(supplier, BookingStatus.OnHold));

    [Fact]
    public void The_read_back_delay_grows_and_is_bounded()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), BookingStateMachine.ReadBackDelay(0));
        Assert.Equal(TimeSpan.FromMinutes(2), BookingStateMachine.ReadBackDelay(1));
        Assert.Equal(TimeSpan.FromMinutes(8), BookingStateMachine.ReadBackDelay(3));
        Assert.Equal(TimeSpan.FromHours(6), BookingStateMachine.ReadBackDelay(30));
    }

    [Fact]
    public async Task Confirming_a_draft_is_a_409_and_calls_nobody()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        var commits = world.Unit.Commits;
        await BookingWorld.RefusedAsync(() => world.Actions().ConfirmAsync(booking.Id, Ada, CancellationToken.None), OctoErrors.BookingNotAllowed);
        Assert.Empty(world.Supplier.Calls);
        Assert.Equal(BookingStatus.Draft, booking.Status);
        Assert.Equal(commits, world.Unit.Commits);
    }

    [Fact]
    public async Task Reserving_twice_is_a_409_and_sends_one_post_bookings()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        await BookingWorld.RefusedAsync(() => world.Actions().ReserveAsync(booking.Id, CancellationToken.None), OctoErrors.BookingNotAllowed);
        Assert.Equal(["reserve"], world.Supplier.Calls);
    }

    [Fact]
    public async Task A_draft_without_unit_items_is_not_reserved()
    {
        var world = new BookingWorld();
        var booking = await world.Service().CreateAsync(new CreateBooking(world.Slot.Id, null), CancellationToken.None);
        await BookingWorld.RefusedAsync(() => world.Actions().ReserveAsync(booking.Id, CancellationToken.None), OctoErrors.BookingNoUnitItems);
        Assert.Empty(world.Supplier.Calls);
        Assert.Equal(BookingStatus.Draft, booking.Status);
    }

    [Fact]
    public async Task An_action_on_a_booking_that_does_not_exist_is_not_found()
    {
        var world = new BookingWorld();
        var missing = await Assert.ThrowsAsync<EolentException>(() => world.Actions().ReserveAsync(Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal(404, missing.Status);
    }

    // ---- The lifecycle ----

    [Fact]
    public async Task Reserve_sends_the_uuid_the_ids_and_one_unit_per_item_and_copies_the_hold()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync("R-9");
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);

        var sent = Assert.Single(world.Supplier.Reservations);
        Assert.Equal(booking.Uuid, sent.Uuid);
        Assert.Equal("PRODUCT-1", sent.ProductId);
        Assert.Equal("DEFAULT", sent.OptionId);
        Assert.Equal(world.Slot.SupplierId, sent.AvailabilityId);
        Assert.Equal(["ADULT", "CHILD"], sent.UnitIds);
        Assert.Equal("R-9", sent.ResellerReference);
        Assert.Equal(BookingStatus.OnHold, booking.Status);
        Assert.Equal("ON_HOLD", booking.SupplierStatus);
        Assert.Equal("SUP-1", booking.SupplierReference);
        Assert.NotNull(booking.UtcExpiresAt);
        Assert.Null(booking.NextReadBackAt);
        Assert.Null(booking.LastError);
    }

    [Fact]
    public async Task Hold_extend_confirm_cancel_follow_the_suppliers_answers()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        var actions = world.Actions();
        await actions.ReserveAsync(booking.Id, CancellationToken.None);
        await actions.ExtendAsync(booking.Id, CancellationToken.None);
        Assert.Equal(BookingStatus.OnHold, booking.Status);
        await actions.ConfirmAsync(booking.Id, Ada, CancellationToken.None);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal("Ada Lovelace", booking.FullName);
        Assert.Null(booking.UtcExpiresAt);
        await actions.CancelAsync(booking.Id, new CancelBooking("test"), CancellationToken.None);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal("CANCELLED", booking.SupplierStatus);
        Assert.Equal(["reserve", "extend", "confirm", "cancel"], world.Supplier.Calls);
    }

    [Fact]
    public async Task Cancelling_a_hold_that_the_supplier_answers_expired_is_expired()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        world.Supplier.Answer = static _ => new SupplierBooking(null, "EXPIRED", "SUP-1", null);
        await world.Actions().CancelAsync(booking.Id, null, CancellationToken.None);
        Assert.Equal(BookingStatus.Expired, booking.Status);
        Assert.Equal("EXPIRED", booking.SupplierStatus);
    }

    [Fact]
    public async Task Confirm_needs_a_name_and_an_email_address()
    {
        var world = new BookingWorld();
        var booking = await world.InStateAsync(BookingStatus.OnHold);
        await Assert.ThrowsAsync<EolentValidationException>(() => world.Actions().ConfirmAsync(booking.Id, new ConfirmBooking("", "ada@example.com"), CancellationToken.None));
        await Assert.ThrowsAsync<EolentValidationException>(() => world.Actions().ConfirmAsync(booking.Id, new ConfirmBooking("Ada", "not an address"), CancellationToken.None));
        Assert.Empty(world.Supplier.Calls);
    }

    // ---- Refusals of the supplier (decision 8) ----

    [Fact]
    public async Task A_refused_confirm_is_a_409_records_the_suppliers_code_and_keeps_the_hold()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        world.Supplier.Failure = FakeSupplier.Refused("UNPROCESSABLE_ENTITY");

        var refused = await BookingWorld.RefusedAsync(() => world.Actions().ConfirmAsync(booking.Id, Ada, CancellationToken.None), OctoErrors.SupplierRefused);
        Assert.Equal("UNPROCESSABLE_ENTITY", refused.Arguments["supplierError"]);
        Assert.Equal(BookingStatus.OnHold, booking.Status);
        Assert.Equal("ON_HOLD", booking.SupplierStatus);
        Assert.StartsWith("UNPROCESSABLE_ENTITY", booking.LastError, StringComparison.Ordinal);
        Assert.Null(booking.NextReadBackAt);

        // The next attempt that succeeds clears the error.
        world.Supplier.Failure = null;
        await world.Actions().ConfirmAsync(booking.Id, Ada, CancellationToken.None);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Null(booking.LastError);
    }

    [Fact]
    public async Task A_refused_reserve_keeps_the_draft()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.Failure = FakeSupplier.Refused("INVALID_AVAILABILITY_ID");
        await BookingWorld.RefusedAsync(() => world.Actions().ReserveAsync(booking.Id, CancellationToken.None), OctoErrors.SupplierRefused);
        Assert.Equal(BookingStatus.Draft, booking.Status);
        Assert.Contains("INVALID_AVAILABILITY_ID", booking.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connection_that_is_not_configured_keeps_the_state_nothing_was_sent()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.Failure = new SupplierCallException(SupplierFailure.NotConfigured, "NOT_CONFIGURED", null, "No key.");
        await BookingWorld.RefusedAsync(() => world.Actions().ReserveAsync(booking.Id, CancellationToken.None), OctoErrors.SupplierNotConfigured);
        Assert.Equal(BookingStatus.Draft, booking.Status);
    }

    // ---- The rule of Unknown (decision 7, OC4 item 3) ----

    [Fact]
    public async Task The_booking_is_committed_as_unknown_before_the_call_so_no_call_runs_inside_a_transaction()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        string? statusDuringCall = null;
        var commitsBeforeCall = -1;
        var commitsAtStart = world.Unit.Commits;
        world.Supplier.During = _ =>
        {
            statusDuringCall = booking.Status;
            commitsBeforeCall = world.Unit.Commits;
        };
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        Assert.Equal(BookingStatus.Unknown, statusDuringCall);
        Assert.Equal(commitsAtStart + 1, commitsBeforeCall);
        Assert.Equal(commitsAtStart + 2, world.Unit.Commits);
    }

    [Fact]
    public async Task A_reserve_without_an_answer_is_unknown_answered_and_a_read_back_is_scheduled()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        var answered = await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        Assert.Same(booking, answered);
        Assert.Equal(BookingStatus.Unknown, booking.Status);
        Assert.StartsWith("NO_ANSWER", booking.LastError, StringComparison.Ordinal);
        Assert.Equal(BookingWorld.Start + BookingStateMachine.ReadBackDelay(0), booking.NextReadBackAt);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("extend")]
    public async Task Any_changing_call_without_an_answer_is_unknown(string action)
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        var actions = world.Actions();
        await (action switch
        {
            "confirm" => actions.ConfirmAsync(booking.Id, Ada, CancellationToken.None),
            "cancel" => actions.CancelAsync(booking.Id, null, CancellationToken.None),
            _ => actions.ExtendAsync(booking.Id, CancellationToken.None),
        });
        Assert.Equal(BookingStatus.Unknown, booking.Status);
    }

    [Fact]
    public async Task In_unknown_every_action_but_read_back_and_mark_failed_is_a_409_and_post_bookings_is_never_sent_again()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        world.Supplier.Failure = null;
        var actions = world.Actions();

        await BookingWorld.RefusedAsync(() => actions.ReserveAsync(booking.Id, CancellationToken.None), OctoErrors.BookingNotAllowed);
        await BookingWorld.RefusedAsync(() => actions.ConfirmAsync(booking.Id, Ada, CancellationToken.None), OctoErrors.BookingNotAllowed);
        await BookingWorld.RefusedAsync(() => actions.CancelAsync(booking.Id, null, CancellationToken.None), OctoErrors.BookingNotAllowed);
        await BookingWorld.RefusedAsync(() => actions.ExtendAsync(booking.Id, CancellationToken.None), OctoErrors.BookingNotAllowed);
        Assert.Equal(["reserve"], world.Supplier.Calls);
        Assert.Equal(BookingStatus.Unknown, booking.Status);
    }

    [Fact]
    public async Task A_read_back_that_finds_the_booking_copies_the_suppliers_state()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        world.Supplier.Failure = null;

        await world.Actions().ReadBackAsync(booking.Id, CancellationToken.None);
        Assert.Equal(BookingStatus.OnHold, booking.Status);
        Assert.Equal("ON_HOLD", booking.SupplierStatus);
        Assert.Equal("SUP-1", booking.SupplierReference);
        Assert.Null(booking.LastError);
        Assert.Null(booking.NextReadBackAt);
        Assert.Equal(["reserve", "read"], world.Supplier.Calls);
    }

    [Theory]
    [InlineData("INVALID_BOOKING_UUID", 400)]
    [InlineData("NOT_FOUND", 404)]
    public async Task A_read_back_of_an_unknown_booking_the_supplier_does_not_have_is_a_draft_again(string code, int status)
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        var uuid = booking.Uuid;
        world.Supplier.Failure = FakeSupplier.Refused(code, status);

        await world.Actions().ReadBackAsync(booking.Id, CancellationToken.None);
        Assert.Equal(BookingStatus.Draft, booking.Status);
        Assert.Null(booking.SupplierStatus);
        Assert.Null(booking.NextReadBackAt);
        Assert.Equal(uuid, booking.Uuid);

        // A draft again: it may be reserved again, under the same uuid.
        world.Supplier.Failure = null;
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        Assert.Equal(BookingStatus.OnHold, booking.Status);
        Assert.Equal(2, world.Supplier.Reservations.Count);
        Assert.All(world.Supplier.Reservations, r => Assert.Equal(uuid, r.Uuid));
    }

    [Fact]
    public async Task A_read_back_without_an_answer_or_with_another_error_keeps_unknown_and_delays_the_next_one_more_each_time()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);

        await BookingWorld.RefusedAsync(() => world.Actions().ReadBackAsync(booking.Id, CancellationToken.None), OctoErrors.SupplierNoAnswer);
        Assert.Equal(BookingStatus.Unknown, booking.Status);
        Assert.Equal(1, booking.ReadBackAttempts);
        Assert.Equal(BookingWorld.Start + TimeSpan.FromMinutes(2), booking.NextReadBackAt);

        world.Supplier.Failure = FakeSupplier.Refused("INTERNAL_SERVER_ERROR", 500);
        await BookingWorld.RefusedAsync(() => world.Actions().ReadBackAsync(booking.Id, CancellationToken.None), OctoErrors.SupplierRefused);
        Assert.Equal(BookingStatus.Unknown, booking.Status);
        Assert.Equal(2, booking.ReadBackAttempts);
        Assert.Equal(BookingWorld.Start + TimeSpan.FromMinutes(4), booking.NextReadBackAt);
        Assert.Equal(1, world.Supplier.Calls.Count(static c => c == "reserve"));
    }

    [Fact]
    public async Task A_read_back_of_a_hold_that_expired_at_the_supplier_is_expired()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        world.Supplier.Answer = static _ => new SupplierBooking(null, "EXPIRED", "SUP-1", null);
        await world.Actions().ReadBackAsync(booking.Id, CancellationToken.None);
        Assert.Equal(BookingStatus.Expired, booking.Status);
    }

    [Fact]
    public async Task A_read_back_of_a_confirmed_booking_the_supplier_does_not_have_is_a_409_and_keeps_it()
    {
        var world = new BookingWorld();
        var booking = await world.InStateAsync(BookingStatus.Confirmed);
        world.Supplier.Failure = FakeSupplier.Refused("INVALID_BOOKING_UUID");
        await BookingWorld.RefusedAsync(() => world.Actions().ReadBackAsync(booking.Id, CancellationToken.None), OctoErrors.SupplierRefused);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Contains("INVALID_BOOKING_UUID", booking.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mark_failed_leaves_unknown_without_a_call_and_is_refused_elsewhere()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        await BookingWorld.RefusedAsync(() => world.Actions().MarkFailedAsync(booking.Id, CancellationToken.None), OctoErrors.BookingNotAllowed);
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        await world.Actions().ReserveAsync(booking.Id, CancellationToken.None);
        var calls = world.Supplier.Calls.Count;

        await world.Actions().MarkFailedAsync(booking.Id, CancellationToken.None);
        Assert.Equal(BookingStatus.Failed, booking.Status);
        Assert.Null(booking.NextReadBackAt);
        Assert.Equal(calls, world.Supplier.Calls.Count);
        await BookingWorld.RefusedAsync(() => world.Actions().ReserveAsync(booking.Id, CancellationToken.None), OctoErrors.BookingNotAllowed);
    }

    [Fact]
    public async Task An_outcome_that_loses_a_race_is_a_409_and_the_booking_stays_as_the_other_writer_left_it()
    {
        var world = new BookingWorld();
        var booking = await world.DraftAsync();
        world.Supplier.During = _ => world.Unit.LoseNextCommit = true;
        await BookingWorld.RefusedAsync(() => world.Actions().ReserveAsync(booking.Id, CancellationToken.None), OctoErrors.BookingChanged);
        Assert.Single(world.Supplier.Reservations);
    }

    // ---- The scheduled read-back (OC4 item 5) ----

    [Fact]
    public async Task The_job_reads_back_only_the_unknown_bookings_that_are_due()
    {
        var world = new BookingWorld();
        var lost = await world.DraftAsync("lost");
        var held = await world.DraftAsync("held");
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        await world.Actions().ReserveAsync(lost.Id, CancellationToken.None);
        world.Supplier.Failure = null;
        await world.Actions().ReserveAsync(held.Id, CancellationToken.None);
        var job = new BookingsReadBackJob(world.Actions(), Microsoft.Extensions.Logging.Abstractions.NullLogger<BookingsReadBackJob>.Instance);

        // Not due yet: the first read-back waits a minute after the lost answer.
        await job.RunAsync(Context(), CancellationToken.None);
        Assert.DoesNotContain("read", world.Supplier.Calls);

        world.Time.Now = BookingWorld.Start.AddMinutes(1);
        await job.RunAsync(Context(), CancellationToken.None);
        Assert.Equal(1, world.Supplier.Calls.Count(static c => c == "read"));
        Assert.Equal(BookingStatus.OnHold, lost.Status);
        Assert.Equal(BookingStatus.OnHold, held.Status);
    }

    [Fact]
    public async Task A_job_whose_read_back_fails_records_the_run_as_failed_and_schedules_the_next_later()
    {
        var world = new BookingWorld();
        var lost = await world.DraftAsync();
        world.Supplier.Failure = FakeSupplier.NoAnswer();
        await world.Actions().ReserveAsync(lost.Id, CancellationToken.None);
        world.Time.Now = BookingWorld.Start.AddMinutes(1);
        var job = new BookingsReadBackJob(world.Actions(), Microsoft.Extensions.Logging.Abstractions.NullLogger<BookingsReadBackJob>.Instance);

        await Assert.ThrowsAsync<EolentException>(() => job.RunAsync(Context(), CancellationToken.None));
        Assert.Equal(BookingStatus.Unknown, lost.Status);
        Assert.Equal(world.Time.Now + TimeSpan.FromMinutes(2), lost.NextReadBackAt);

        // Not due again a minute later.
        world.Time.Now += TimeSpan.FromMinutes(1);
        await job.RunAsync(Context(), CancellationToken.None);
        Assert.Equal(1, world.Supplier.Calls.Count(static c => c == "read"));
    }

    private static Eolent.Kernel.Jobs.JobContext Context() => new(BookingsReadBackJob.Name, Guid.CreateVersion7(), Guid.CreateVersion7(), BookingWorld.Start, Eolent.Kernel.Jobs.JobTrigger.Schedule, 1, 1);
}
