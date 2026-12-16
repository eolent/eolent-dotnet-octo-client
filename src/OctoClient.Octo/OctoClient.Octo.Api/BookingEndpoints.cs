using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Eolent.Kernel.AspNetCore;
using Eolent.Kernel.Errors;
using Eolent.Kernel.Manifests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Api;

/// <summary>A Booking as the API shows it: <c>id</c>, <c>createdAt</c> and <c>updatedAt</c> are on every persisted resource (spec/api-conventions.md section 4); <c>version</c> is the concurrency token.</summary>
public sealed record BookingResponse(Guid Id, string? ResellerReference, Guid Uuid, string Status, string? SupplierStatus, string? SupplierReference, Guid AvailabilitySlotId, Guid ProductOptionId, string? AvailabilityId, string? SupplierProductId, string? SupplierOptionId, DateTimeOffset? UtcExpiresAt, string? FullName, string? EmailAddress, string? LastError, int? ReadBackAttempts, DateTimeOffset? NextReadBackAt, string Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>The envelope of a list (spec/api-conventions.md section 5).</summary>
public sealed record BookingListResponse(IReadOnlyList<BookingResponse> Items, string? NextCursor, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalCount = null);

/// <summary>The operations of the Booking. Each is declared once, with <c>EolentOperation</c>: the OpenAPI description and the manifest <c>operations</c> are generated from these declarations.</summary>
public static class BookingEndpoints
{
    private const string Module = OctoEndpoints.Module;

    private const string CursorPurpose = "octo-bookings";

    private static readonly ListQuerySpec Spec = new()
    {
        Sortable = ["createdAt"],
        Filterable = [new ListFilterSpec("id", ListFilterType.Uuid), new ListFilterSpec("availabilitySlotId", ListFilterType.Uuid)],
        DefaultSort = new ListSort("createdAt", Descending: true),
        Searchable = true,
    };

    /// <summary>Maps the operations of the Booking.</summary>
    public static IEndpointRouteBuilder MapBookingOperations(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet("/api/v1/bookings", (Func<HttpContext, BookingService, ListCursorCodec, Task<IResult>>)ListAsync)
            .RequirePermission("Octo.Bookings.Read")
            .EolentOperation(Module, "octoBookingsList", Tenancy.TenantScoped, "Booking", "The Bookings of the current tenant.")
            .EolentList(Spec)
            .Produces<BookingListResponse>(StatusCodes.Status200OK);
        endpoints.MapPost("/api/v1/bookings", (Func<HttpContext, BookingService, Task<IResult>>)CreateAsync)
            .RequirePermission("Octo.Bookings.Create")
            .EolentOperation(Module, "octoBookingsCreate", Tenancy.TenantScoped, "Booking", "Create a Booking.")
            .Idempotent()
            .Accepts<CreateBooking>("application/json")
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status201Created);
        endpoints.MapGet("/api/v1/bookings/{bookingId}", (Func<string, HttpContext, BookingService, Task<IResult>>)GetAsync)
            .RequirePermission("Octo.Bookings.Read")
            .EolentOperation(Module, "octoBookingsGet", Tenancy.TenantScoped, "Booking", "One Booking of the current tenant.")
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status200OK);
        MapAction(endpoints, "reserve", "Reserve", "octoBookingsReserve", "Sends a draft to the supplier (POST /bookings, never repeated): the supplier holds it (OnHold). No answer: Unknown, answered 200. 409 when the state does not allow it (nothing is sent) or the supplier refuses (lastError; the state stays).", static (id, _, actions, ct) => actions.ReserveAsync(id, ct));
        endpoints.MapPost("/api/v1/bookings/{bookingId}/actions/confirm", (Func<string, ConfirmBooking, HttpContext, BookingActionService, Task<IResult>>)ConfirmAsync)
            .RequirePermission("Octo.Bookings.Confirm")
            .EolentOperation(Module, "octoBookingsConfirm", Tenancy.TenantScoped, "Booking", "Confirms a hold at the supplier with the lead traveller (fullName, emailAddress). No answer: Unknown, answered 200. 409 when the state does not allow it or the supplier refuses (lastError; the state stays).")
            .Accepts<ConfirmBooking>("application/json")
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status200OK);
        endpoints.MapPost("/api/v1/bookings/{bookingId}/actions/cancel", (Func<string, CancelBooking?, HttpContext, BookingActionService, Task<IResult>>)CancelAsync)
            .RequirePermission("Octo.Bookings.Cancel")
            .EolentOperation(Module, "octoBookingsCancel", Tenancy.TenantScoped, "Booking", "Cancels a hold or a confirmed booking at the supplier (reason optional). No answer: Unknown, answered 200. 409 when the state does not allow it or the supplier refuses.")
            .Accepts<CancelBooking>("application/json")
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status200OK);
        MapAction(endpoints, "extend", "Extend", "octoBookingsExtend", "Extends a hold at the supplier. No answer: Unknown, answered 200. 409 when the state does not allow it or the supplier refuses.", static (id, _, actions, ct) => actions.ExtendAsync(id, ct));
        MapAction(endpoints, "read-back", "ReadBack", "octoBookingsReadBack", "Reads the booking back from the supplier (GET /bookings/{uuid}) and copies its state; an Unknown booking the supplier does not have goes back to Draft. 409 when the supplier fails (the state stays).", static (id, _, actions, ct) => actions.ReadBackAsync(id, ct));
        MapAction(endpoints, "mark-failed", "MarkFailed", "octoBookingsMarkFailed", "Gives up an Unknown booking: Failed, without a call. 409 in any other state.", static (id, _, actions, ct) => actions.MarkFailedAsync(id, ct));
        return endpoints;
    }

    private static void MapAction(IEndpointRouteBuilder endpoints, string verb, string permission, string operationId, string description, Func<Guid, HttpContext, BookingActionService, System.Threading.CancellationToken, Task<Booking>> action)
    {
        endpoints.MapPost("/api/v1/bookings/{bookingId}/actions/" + verb, async (string bookingId, HttpContext context, BookingActionService actions) =>
            {
                var entity = await action(ParseId(bookingId), context, actions, context.RequestAborted).ConfigureAwait(false);
                return Answer(context, entity);
            })
            .RequirePermission("Octo.Bookings." + permission)
            .EolentOperation(Module, operationId, Tenancy.TenantScoped, "Booking", description)
            .EmitsETag()
            .Produces<BookingResponse>(StatusCodes.Status200OK);
    }

    private static async Task<IResult> ConfirmAsync(string bookingId, ConfirmBooking body, HttpContext context, BookingActionService actions)
        => Answer(context, await actions.ConfirmAsync(ParseId(bookingId), body, context.RequestAborted).ConfigureAwait(false));

    // The body is optional: no body is a cancellation without a reason.
    private static async Task<IResult> CancelAsync(string bookingId, CancelBooking? body, HttpContext context, BookingActionService actions)
        => Answer(context, await actions.CancelAsync(ParseId(bookingId), body, context.RequestAborted).ConfigureAwait(false));

    private static IResult Answer(HttpContext context, Booking entity)
    {
        context.Response.SetETag(entity);
        return Results.Ok(Show(entity));
    }

    private static BookingResponse Show(Booking entity) => new(entity.Id, entity.ResellerReference, entity.Uuid, entity.Status, entity.SupplierStatus, entity.SupplierReference, entity.AvailabilitySlotId, entity.ProductOptionId, entity.AvailabilityId, entity.SupplierProductId, entity.SupplierOptionId, entity.UtcExpiresAt, entity.FullName, entity.EmailAddress, entity.LastError, entity.ReadBackAttempts, entity.NextReadBackAt, entity.Version, entity.CreatedAt, entity.UpdatedAt);

    private static async Task<IResult> CreateAsync(HttpContext context, BookingService service)
    {
        // A body that is not JSON is a Malformed validation error (the problem-details middleware); a body that is JSON but not valid is the validator's.
        var request = await context.Request.ReadFromJsonAsync<CreateBooking>(context.RequestAborted).ConfigureAwait(false)
            ?? throw new EolentValidationException([new ValidationItem("Eolent.Validation.Malformed")]);
        var entity = await service.CreateAsync(request, context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Created($"/api/v1/bookings/{entity.Id}", Show(entity));
    }

    private static async Task<IResult> GetAsync(string bookingId, HttpContext context, BookingService service)
    {
        var entity = await service.GetRequiredAsync(ParseId(bookingId), context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(Show(entity));
    }

    private static async Task<IResult> ListAsync(HttpContext context, BookingService service, ListCursorCodec codec)
    {
        var request = ListQueryParser.Parse(context.Request, Spec);
        var sort = request.Sort[0];
        if (request.Sort.Count > 1 || sort.Property != "createdAt" || !sort.Descending)
        {
            // Newest first only; add the sorts the entity needs here and in Spec.
            throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
        }

        var filter = new BookingFilter(Ids(request, "id"), Ids(request, "availabilitySlotId"));
        if (request.Search is { } text)
        {
            // A search is by its text only: a filter with it is refused, not ignored.
            if (request.Equal.Count > 0)
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("filter[" + request.Equal.Keys.First() + "]")]);
            }

            // A search is one page of the first matches, like the search of the people of Parties: typing more narrows it. No cursor is issued for it, so none is accepted.
            if (request.Cursor is not null)
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("cursor")]);
            }

            // A search has no total and its own order (by ResellerReference): asking for either is refused, not ignored.
            if (request.IncludeTotal)
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("includeTotal")]);
            }

            if (context.Request.Query.ContainsKey("sort"))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
            }

            var found = await service.FindAsync(text, request.Limit, context.RequestAborted).ConfigureAwait(false);
            return Results.Json(new BookingListResponse([.. found.Select(Show)], null, null));
        }

        BookingPosition? after = null;
        if (request.Cursor is not null)
        {
            var position = codec.Decode(CursorPurpose, request, request.Cursor);
            if (position is null || position.Count != 2 || !Guid.TryParse(position[1], out var id)
                || !DateTimeOffset.TryParse(position[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var created))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("cursor")]);
            }

            after = new BookingPosition(created, id);
        }

        int? total = request.IncludeTotal ? await service.CountAsync(filter, context.RequestAborted).ConfigureAwait(false) : null;
        var page = await service.ListAsync(request.Limit, after, filter, context.RequestAborted).ConfigureAwait(false);
        string? next = null;
        if (page.HasMore)
        {
            var last = page.Items[^1];
            next = codec.Encode(CursorPurpose, request, [last.CreatedAt.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture), last.Id.ToString()]);
        }

        return Results.Json(new BookingListResponse([.. page.Items.Select(Show)], next, total));
    }

    // The ids of a filter (filter[id]=a,b, or that of a reference field), or null when it is not given; the parser has already checked that each is a UUID.
    private static Guid[]? Ids(ListRequest request, string name)
        => request.Equal.TryGetValue(name, out var values) ? [.. values.Cast<Guid>()] : null;

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
