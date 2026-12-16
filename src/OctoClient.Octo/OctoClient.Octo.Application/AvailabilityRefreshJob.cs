using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Jobs;
using Microsoft.Extensions.Logging;

namespace OctoClient.Octo.Application;

/// <summary>
/// The job <c>Octo.Availability.Refresh</c> (spec/jobs.md). It runs once per active tenant, each run in that tenant's context: never loop over tenants here. It runs on the schedule "*/15 * * * *" (UTC).
/// </summary>
/// <remarks>
/// Do the work through the module's services and save through the unit of work, so validation, events and audit apply (the changes are audited with the <c>system</c> actor naming the job).
/// The work must be safe to run again for the same occurrence (upsert on a natural key, pass an outside service's idempotency key): an attempt that was interrupted runs again. Observe the
/// cancellation token: it is cancelled at the job's timeout and when the application stops.
/// </remarks>
public sealed partial class AvailabilityRefreshJob(AvailabilityRefreshService refresh, ILogger<AvailabilityRefreshJob> logger) : IJob
{
    /// <summary>The job's name in the manifest.</summary>
    public const string Name = "Octo.Availability.Refresh";

    /// <inheritdoc />
    /// <remarks>
    /// Refreshes the window of the setting <c>Octo.Availability.Days</c> for every option. An option whose refresh fails keeps its slots and does not stop the others; when any failed, the run
    /// throws the first failure at the end so the jobs module records the run as failed. A repeat is harmless: a refresh makes the window equal to the supplier's answer.
    /// </remarks>
    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        EolentException? first = null;
        var failed = 0;
        var options = await refresh.ListOptionIdsAsync(cancellationToken).ConfigureAwait(false);
        foreach (var optionId in options)
        {
            try
            {
                await refresh.RefreshAsync(optionId, null, cancellationToken).ConfigureAwait(false);
            }
            catch (EolentException exception) when (exception.Status == 404)
            {
                // The product sync removed the option since the list was read: nothing to refresh.
            }
            catch (EolentException exception)
            {
                first ??= exception;
                failed++;
            }
        }

        if (first is not null)
        {
            LogFailed(logger, failed, options.Count);
            throw first;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The availability refresh failed for {Failed} of {Total} options; their slots were kept as they were")]
    private static partial void LogFailed(ILogger logger, int failed, int total);
}
