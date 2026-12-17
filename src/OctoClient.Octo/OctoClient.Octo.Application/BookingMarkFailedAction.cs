using System;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>
/// The action mark-failed of a Booking (<c>POST /api/v1/bookings/{id}/actions/mark-failed</c>, permission <c>Octo.Bookings.MarkFailed</c>). Write what it does in
/// <see cref="RunAsync"/>: change the Booking (and call another module or an outside service through its interface), then commit once through the unit of work, so validation, events and the
/// audit apply. A refusal is an <c>EolentException</c> with a code of the module's manifest (<c>errors</c>).
/// </summary>
public sealed class BookingMarkFailedAction
{
    private readonly BookingWorkflow _work;

    /// <summary>Creates the action.</summary>
    public BookingMarkFailedAction(BookingWorkflow work)
    {
        ArgumentNullException.ThrowIfNull(work);
        _work = work;
    }

    /// <summary>Runs the action on a loaded Booking of the current tenant.</summary>
    public async Task<Booking> RunAsync(Booking entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return await _work.MarkFailedAsync(entity, cancellationToken).ConfigureAwait(false);
    }
}
