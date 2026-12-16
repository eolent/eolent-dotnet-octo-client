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

/// <summary>The action cancel of a Booking, declared once with <c>EolentOperation</c> (the OpenAPI description and the manifest <c>operations</c> are generated from it).</summary>
public static class BookingCancelEndpoints
{
    private const string Module = OctoEndpoints.Module;

    /// <summary>Maps <c>POST /api/v1/bookings/{bookingId}/actions/cancel</c>.</summary>
    public static IEndpointRouteBuilder MapBookingCancelAction(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/v1/bookings/{bookingId}/actions/cancel", (Func<string, HttpContext, BookingService, BookingCancelAction, Task<IResult>>)RunAsync)
            .RequirePermission("Octo.Bookings.Cancel")
            .EolentOperation(Module, "octoBookingsCancel", Tenancy.TenantScoped, "Booking", "Cancel a Booking.")
            .Accepts<BookingCancelRequest>("application/json")
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status200OK);
        return endpoints;
    }

    private static async Task<IResult> RunAsync(string bookingId, HttpContext context, BookingService service, BookingCancelAction action)
    {
        var entity = await service.GetRequiredAsync(ParseId(bookingId), context.RequestAborted).ConfigureAwait(false);

        // An empty body, null or a body that is not JSON is a Malformed validation error (JsonBody); one that is JSON but not valid is the validator's.
        // The body is optional here: no body at all is the request with nothing in it (edited by hand: the generator has no optional body).
        var request = OctoRequests.HasNoBody(context.Request)
            ? new BookingCancelRequest(null)
            : await context.Request.ReadJsonBodyAsync<BookingCancelRequest>(context.RequestAborted).ConfigureAwait(false);
        await action.RunAsync(entity, request, context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(BookingEndpoints.Show(entity));
    }

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
