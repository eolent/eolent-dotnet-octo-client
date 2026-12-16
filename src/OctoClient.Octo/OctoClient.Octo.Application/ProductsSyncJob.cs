using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Jobs;

namespace OctoClient.Octo.Application;

/// <summary>
/// The job <c>Octo.Products.Sync</c> (spec/jobs.md). It runs once per active tenant, each run in that tenant's context: never loop over tenants here. It runs on the schedule "0 * * * *" (UTC).
/// </summary>
/// <remarks>
/// Do the work through the module's services and save through the unit of work, so validation, events and audit apply (the changes are audited with the <c>system</c> actor naming the job).
/// The work must be safe to run again for the same occurrence (upsert on a natural key, pass an outside service's idempotency key): an attempt that was interrupted runs again. Observe the
/// cancellation token: it is cancelled at the job's timeout and when the application stops.
/// </remarks>
public sealed class ProductsSyncJob(ProductSyncService sync) : IJob
{
    /// <summary>The job's name in the manifest.</summary>
    public const string Name = "Octo.Products.Sync";

    /// <inheritdoc />
    /// <remarks>A failed sync throws: the mirror is kept as it was and the run records the error (code and supplier error, never a credential). A repeat is harmless: the sync makes the mirror equal to the supplier's list.</remarks>
    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        await sync.SyncAsync(cancellationToken).ConfigureAwait(false);
    }
}
