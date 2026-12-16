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

/// <summary>The action extend of a Booking, declared once with <c>EolentOperation</c> (the OpenAPI description and the manifest <c>operations</c> are generated from it).</summary>
public static class BookingExtendEndpoints
{
    private const string Module = OctoEndpoints.Module;

    /// <summary>Maps <c>POST /api/v1/bookings/{bookingId}/actions/extend</c>.</summary>
    public static IEndpointRouteBuilder MapBookingExtendAction(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/v1/bookings/{bookingId}/actions/extend", (Func<string, HttpContext, BookingService, BookingExtendAction, Task<IResult>>)RunAsync)
            .RequirePermission("Octo.Bookings.Extend")
            .EolentOperation(Module, "octoBookingsExtend", Tenancy.TenantScoped, "Booking", "Extend a Booking.")
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status200OK);
        return endpoints;
    }

    private static async Task<IResult> RunAsync(string bookingId, HttpContext context, BookingService service, BookingExtendAction action)
    {
        var entity = await service.GetRequiredAsync(ParseId(bookingId), context.RequestAborted).ConfigureAwait(false);
        await action.RunAsync(entity, context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(BookingEndpoints.Show(entity));
    }

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
