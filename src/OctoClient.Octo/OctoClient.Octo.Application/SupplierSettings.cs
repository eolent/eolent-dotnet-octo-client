using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Settings;

namespace OctoClient.Octo.Application;

/// <summary>The settings of the supplier connection that the module's own code reads (the base address and the key are read by the kernel's client pipeline).</summary>
/// <param name="Capabilities">The value of <c>Octo-Capabilities</c>, sent on every request (OCTO requires the header, empty or not).</param>
/// <param name="TestMode">Whether every request sends <c>Octo-Env: test</c>.</param>
/// <param name="AvailabilityDays">The availability window in days.</param>
public sealed record SupplierConnection(string Capabilities, bool TestMode, int AvailabilityDays);

/// <summary>Reads <see cref="SupplierConnection" /> for the current tenant.</summary>
public interface ISupplierSettings
{
    /// <summary>The connection settings, read now (an operator's change applies to the next request).</summary>
    Task<SupplierConnection> GetAsync(CancellationToken cancellationToken);
}

/// <summary>The settings declared in <c>module.json</c>, read through <see cref="ISettings" />.</summary>
public sealed class SupplierSettings(ISettings settings) : ISupplierSettings
{
    /// <summary>The setting of the capabilities header.</summary>
    public const string CapabilitiesSetting = "Octo.Supplier.Capabilities";

    /// <summary>The setting of the test mode.</summary>
    public const string TestModeSetting = "Octo.Supplier.TestMode";

    /// <summary>The setting of the availability window in days.</summary>
    public const string AvailabilityDaysSetting = "Octo.Availability.Days";

    /// <inheritdoc />
    public async Task<SupplierConnection> GetAsync(CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var capabilities = await settings.GetAsync<string>(CapabilitiesSetting, null, cancellationToken).ConfigureAwait(false);
        var testMode = await settings.GetAsync<bool>(TestModeSetting, null, cancellationToken).ConfigureAwait(false);
        var days = await settings.GetAsync<long>(AvailabilityDaysSetting, null, cancellationToken).ConfigureAwait(false);
        return new SupplierConnection(capabilities ?? string.Empty, testMode, (int)Math.Clamp(days, 1, 366));
    }
}
