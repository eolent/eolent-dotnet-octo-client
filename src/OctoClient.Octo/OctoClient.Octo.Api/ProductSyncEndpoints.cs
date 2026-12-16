using System;
using System.Threading.Tasks;
using Eolent.Kernel.AspNetCore;
using Eolent.Kernel.Manifests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OctoClient.Octo.Application;

namespace OctoClient.Octo.Api;

/// <summary>The product sync run now: an action on the collection, written by hand (<c>eolent action add</c> makes actions on one row only).</summary>
public static class ProductSyncEndpoints
{
    private const string Module = OctoEndpoints.Module;

    /// <summary>Maps <c>POST /api/v1/products/actions/sync</c>.</summary>
    public static IEndpointRouteBuilder MapProductSyncAction(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/v1/products/actions/sync", (Func<HttpContext, ProductSync, Task<IResult>>)RunAsync)
            .RequirePermission("Octo.Products.Sync")
            .EolentOperation(Module, "octoProductsSync", Tenancy.TenantScoped, "Product", "Sync the Products from the supplier now.")
            .Produces<ProductSyncResult>(StatusCodes.Status200OK);
        return endpoints;
    }

    private static async Task<IResult> RunAsync(HttpContext context, ProductSync sync)
        => Results.Ok(await sync.SyncAsync(context.RequestAborted).ConfigureAwait(false));
}
