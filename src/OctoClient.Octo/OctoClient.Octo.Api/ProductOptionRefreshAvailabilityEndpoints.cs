using System;
using System.Threading.Tasks;
using Eolent.Kernel.AspNetCore;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Manifests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OctoClient.Octo.Application;

namespace OctoClient.Octo.Api;

/// <summary>The action refresh-availability of a ProductOption, declared once with <c>EolentOperation</c> (the OpenAPI description and the manifest <c>operations</c> are generated from it).</summary>
public static class ProductOptionRefreshAvailabilityEndpoints
{
    private const string Module = OctoEndpoints.Module;

    /// <summary>Maps <c>POST /api/v1/productoptions/{productoptionId}/actions/refresh-availability</c>.</summary>
    public static IEndpointRouteBuilder MapProductOptionRefreshAvailabilityAction(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/v1/productoptions/{productoptionId}/actions/refresh-availability", (Func<string, HttpContext, ProductOptionService, ProductOptionRefreshAvailabilityAction, Task<IResult>>)RunAsync)
            .RequirePermission("Octo.ProductOptions.RefreshAvailability")
            .EolentOperation(Module, "octoProductOptionsRefreshAvailability", Tenancy.TenantScoped, "ProductOption", "Refresh availability a ProductOption.")
            .Accepts<ProductOptionRefreshAvailabilityRequest>("application/json")
            .Produces<RefreshAvailabilityResult>(StatusCodes.Status200OK);
        return endpoints;
    }

    private static async Task<IResult> RunAsync(string productoptionId, HttpContext context, ProductOptionService service, ProductOptionRefreshAvailabilityAction action)
    {
        var entity = await service.GetRequiredAsync(ParseId(productoptionId), context.RequestAborted).ConfigureAwait(false);

        // An empty body, null or a body that is not JSON is a Malformed validation error (JsonBody); one that is JSON but not valid is the validator's.
        // The body is optional here: no body at all is the request with nothing in it (edited by hand: the generator has no optional body).
        var request = OctoRequests.HasNoBody(context.Request)
            ? new ProductOptionRefreshAvailabilityRequest(null)
            : await context.Request.ReadJsonBodyAsync<ProductOptionRefreshAvailabilityRequest>(context.RequestAborted).ConfigureAwait(false);
        var answer = await action.RunAsync(entity, request, context.RequestAborted).ConfigureAwait(false);
        return Results.Ok(answer);
    }

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
