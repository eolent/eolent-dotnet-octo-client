using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Jobs;

namespace OctoClient.Octo.Application;

/// <summary>
/// The job <c>Octo.Availability.Refresh</c> (spec/jobs.md). It runs once per active tenant, each run in that tenant's context: never loop over tenants here. It runs on the schedule "*/15 * * * *" (UTC).
/// </summary>
/// <remarks>
/// Do the work through the module's services and save through the unit of work, so validation, events and audit apply (the changes are audited with the <c>system</c> actor naming the job).
/// The work must be safe to run again for the same occurrence (upsert on a natural key, pass an outside service's idempotency key): an attempt that was interrupted runs again. Observe the
/// cancellation token: it is cancelled at the job's timeout and when the application stops. One item that fails does not stop the others: the run goes on, and fails at the end, so the scheduler
/// records it as failed (and tries it again while attempts are left) and the items that succeeded keep their work.
/// </remarks>
public sealed class AvailabilityRefreshJob : IJob
{
    /// <summary>The job's name in the manifest.</summary>
    public const string Name = "Octo.Availability.Refresh";

    private readonly IOctoMirrorStore _mirror;
    private readonly AvailabilityRefresh _refresh;

    /// <summary>Creates the job.</summary>
    public AvailabilityRefreshJob(IOctoMirrorStore mirror, AvailabilityRefresh refresh)
    {
        ArgumentNullException.ThrowIfNull(mirror);
        ArgumentNullException.ThrowIfNull(refresh);
        _mirror = mirror;
        _refresh = refresh;
    }

    /// <inheritdoc />
    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        // A run cancelled before it starts (the timeout, the application stopping) does no work at all.
        cancellationToken.ThrowIfCancellationRequested();
        var items = await ItemsAsync(cancellationToken).ConfigureAwait(false);
        var failures = new List<Exception>();
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await RunItemAsync(item, cancellationToken).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // One item's failure, whatever it is, must not stop the others; it fails the run at the end.
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                failures.Add(exception);
            }
        }

        if (failures.Count > 0)
        {
            // The run is recorded as failed with this message; each item's failure is kept as an inner exception for the log.
            throw new AggregateException($"{failures.Count} of {items.Count} items of {Name} failed; the others were done.", failures);
        }
    }

    // Every option of the mirror; the window is the setting Octo.AvailabilityDays.
    private async Task<IReadOnlyList<string>> ItemsAsync(CancellationToken cancellationToken)
        => [.. (await _mirror.OptionIdsAsync(cancellationToken).ConfigureAwait(false)).Select(static id => id.ToString())];

    // One option; a failed refresh keeps the option's slots and the others go on.
    private async Task RunItemAsync(string item, CancellationToken cancellationToken) => await _refresh.RefreshAsync(Guid.Parse(item), null, cancellationToken).ConfigureAwait(false);
}
