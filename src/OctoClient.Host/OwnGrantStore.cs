using System;
using System.Collections.Frozen;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Authorization;
using Microsoft.Extensions.Configuration;

namespace OctoClient.Host;

/// <summary>
/// Where the grants of the application's own accounts come from. The accounts listed in <c>Accounts:Administrators</c> (their ids, the <c>sub</c> of their tokens) hold every permission: in a tenant as its
/// administrator (the settings, the audit and every module's permissions). Everyone else holds nothing, so an operation that needs a permission answers 403 until you read what an account may do from your own
/// table (an account, its role, the permissions of the role). <c>tenantId</c> is always the built-in tenant's id (Eolent:Tenancy:BuiltInTenantId): a single deployment has no principal of the host.
/// appsettings.Development.json lists the account that docs/agents/run-locally.md mints a token for; appsettings.json lists nobody, and a deployment lists its first administrators only until your own grants exist.
/// </summary>
public sealed class OwnGrantStore : IGrantStore
{
    private readonly FrozenSet<Guid> _administrators;

    /// <summary>Reads the administrators from the configuration.</summary>
    public OwnGrantStore(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var ids = configuration.GetSection("Accounts:Administrators").Get<string[]>() ?? [];
        _administrators = ids.Select(static id => Guid.TryParse(id, out var parsed) ? parsed : throw new InvalidOperationException($"Accounts:Administrators holds '{id}', which is not an account id (a UUID).")).ToFrozenSet();
    }

    /// <inheritdoc />
    public Task<Grants> GetGrantsAsync(Guid principalId, Guid? tenantId, CancellationToken cancellationToken)
    {
        // An administrator holds the grants of a tenant only: with no tenant (a host request) nobody holds anything.
        if (tenantId is null || !_administrators.Contains(principalId))
        {
            return Task.FromResult(Grants.None);
        }

        return Task.FromResult(new Grants(true, FrozenSet<string>.Empty));
    }
}
