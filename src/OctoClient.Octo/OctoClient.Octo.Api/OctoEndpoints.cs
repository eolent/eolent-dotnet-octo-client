using System;
using Microsoft.AspNetCore.Routing;

namespace OctoClient.Octo.Api;

/// <summary>
/// The operations of the module are those of its entities: each entity has its own <c>Map&lt;Entity&gt;Operations</c> in its own file, declared once with <c>EolentOperation</c> (the OpenAPI description and the
/// manifest <c>operations</c> are generated from these declarations; run the module's tests with <c>EOLENT_UPDATE_MANIFESTS=1</c> to rewrite <c>module.json</c>, then build and run them again to check).
/// <c>eolent entity add</c> adds an entity and one line to <see cref="MapEolentOcto"/>.
/// </summary>
public static class OctoEndpoints
{
    /// <summary>The module's manifest name.</summary>
    public const string Module = "octo";

    /// <summary>Maps the operations of the module.</summary>
    public static IEndpointRouteBuilder MapEolentOcto(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapProductOperations();
        endpoints.MapProductOptionOperations();
        endpoints.MapProductUnitOperations();
        endpoints.MapAvailabilitySlotOperations();
        endpoints.MapBookingOperations();
        endpoints.MapBookingUnitItemOperations();
        endpoints.MapProductOptionRefreshAvailabilityAction();
        endpoints.MapBookingReserveAction();
        endpoints.MapBookingExtendAction();
        endpoints.MapBookingReadBackAction();
        endpoints.MapBookingMarkFailedAction();
        endpoints.MapBookingConfirmAction();
        endpoints.MapBookingCancelAction();
        endpoints.MapProductSyncAction();
        return endpoints;
    }
}
