using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Authorization;
using Microsoft.Extensions.Options;

namespace OctoClient.Host;

/// <summary>The accounts of the application (configuration section <c>Accounts</c>).</summary>
public sealed class OwnGrantOptions
{
    /// <summary>
    /// The ids (the token's <c>sub</c>) of the accounts that are administrators of the built-in tenant: they hold every tenant permission, settings included. An account id is not a secret; the deployment
    /// lists its operators here (environment <c>Accounts__Administrators__0</c>). <c>appsettings.Development.json</c> names the development operator that <c>dev/token.sh</c> mints a token for.
    /// </summary>
    public IList<Guid> Administrators { get; } = [];

    /// <summary>The accounts that may sign in with a password at <c>POST /api/v1/login</c> (<see cref="OwnLogin" />); none by default. <c>dev/up.sh</c> gives the development operator one.</summary>
    public IList<OwnLoginAccount> Logins { get; } = [];
}

/// <summary>
/// Where the grants of the application's own accounts come from. The application has no account tables yet: an account listed in <see cref="OwnGrantOptions.Administrators" /> is a tenant administrator,
/// every other account has <see cref="Grants.None" />. <c>tenantId</c> is always the built-in tenant's id (Eolent:Tenancy:BuiltInTenantId): a single deployment has no principal of the host.
/// </summary>
public sealed class OwnGrantStore(IOptionsMonitor<OwnGrantOptions> options) : IGrantStore
{
    private static readonly Grants Administrator = new(true, new HashSet<string>(StringComparer.Ordinal));

    /// <inheritdoc />
    public Task<Grants> GetGrantsAsync(Guid principalId, Guid? tenantId, CancellationToken cancellationToken)
        => Task.FromResult(tenantId is not null && options.CurrentValue.Administrators.Contains(principalId) ? Administrator : Grants.None);
}
