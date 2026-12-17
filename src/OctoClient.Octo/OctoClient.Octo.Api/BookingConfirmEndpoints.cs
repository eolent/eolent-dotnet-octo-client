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

/// <summary>The action confirm of a Booking, declared once with <c>EolentOperation</c> (the OpenAPI description and the manifest <c>operations</c> are generated from it).</summary>
public static class BookingConfirmEndpoints
{
    private const string Module = OctoEndpoints.Module;

    /// <summary>Maps <c>POST /api/v1/bookings/{bookingId}/actions/confirm</c>.</summary>
    public static IEndpointRouteBuilder MapBookingConfirmAction(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/v1/bookings/{bookingId}/actions/confirm", (Func<string, HttpContext, BookingService, BookingConfirmAction, Task<IResult>>)RunAsync)
            .RequirePermission("Octo.Bookings.Confirm")
            .EolentOperation(Module, "octoBookingsConfirm", Tenancy.TenantScoped, "Booking", "Confirm a Booking.")
            .Accepts<BookingConfirmRequest>("application/json")
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status200OK);
        return endpoints;
    }

    private static async Task<IResult> RunAsync(string bookingId, HttpContext context, BookingService service, BookingConfirmAction action)
    {
        var entity = await service.GetRequiredAsync(ParseId(bookingId), context.RequestAborted).ConfigureAwait(false);

        // An empty body, null or a body that is not JSON is a Malformed validation error (JsonBody); one that is JSON but not valid is the validator's.
        var request = await context.Request.ReadJsonBodyAsync<BookingConfirmRequest>(context.RequestAborted).ConfigureAwait(false);
        await action.RunAsync(entity, request, context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(BookingEndpoints.Show(entity));
    }

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
