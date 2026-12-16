using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Jobs;
using Microsoft.Extensions.Logging;

namespace OctoClient.Octo.Application;

/// <summary>
/// The job <c>Octo.Bookings.ReadBack</c> (spec/jobs.md). It runs once per active tenant, each run in that tenant's context: never loop over tenants here. It runs on the schedule "* * * * *" (UTC).
/// </summary>
/// <remarks>
/// Each run reads back the <c>Unknown</c> bookings whose next read-back is due (<c>nextReadBackAt</c>): one minute after the lost answer, then a delay that doubles after each failed read-back, at
/// most six hours (<c>BookingStateMachine.ReadBackDelay</c>). A booking whose call is still under way is not due (<c>BookingActionService.InFlightGrace</c>). A repeat is harmless: a read-back
/// only copies what the supplier holds.
/// </remarks>
public sealed partial class BookingsReadBackJob(BookingActionService actions, ILogger<BookingsReadBackJob> logger) : IJob
{
    /// <summary>The job's name in the manifest.</summary>
    public const string Name = "Octo.Bookings.ReadBack";

    /// <summary>The most bookings one run reads back; the rest wait for the next run.</summary>
    public const int BatchSize = 50;

    /// <inheritdoc />
    /// <remarks>A booking whose read-back fails keeps its state and its next attempt is scheduled; the others go on. When any failed, the run throws the first failure at the end so the jobs module records the run as failed.</remarks>
    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var due = await actions.ListDueForReadBackAsync(BatchSize, cancellationToken).ConfigureAwait(false);
        EolentException? first = null;
        var failed = 0;
        foreach (var id in due)
        {
            try
            {
                await actions.ReadBackAsync(id, cancellationToken).ConfigureAwait(false);
            }
            catch (EolentException exception) when (exception.Status == 404)
            {
                // Gone since the list was read.
            }
            catch (EolentException exception) when (exception.Code == OctoErrors.BookingChanged)
            {
                // A person changed the booking meanwhile; the unit of work of this run is spent, so the rest waits for the next run.
                first ??= exception;
                failed++;
                break;
            }
            catch (EolentException exception)
            {
                first ??= exception;
                failed++;
            }
        }

        if (first is not null)
        {
            LogFailed(logger, failed, due.Count);
            throw first;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The read-back failed for {Failed} of {Total} Unknown bookings; they stay Unknown and are read back later")]
    private static partial void LogFailed(ILogger logger, int failed, int total);
}
