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

/// <summary>A BookingUnitItem as the API shows it: <c>id</c>, <c>createdAt</c> and <c>updatedAt</c> are on every persisted resource (spec/api-conventions.md section 4); <c>version</c> is the concurrency token.</summary>
public sealed record BookingUnitItemResponse(Guid Id, string? SupplierUnitId, Guid BookingId, Guid ProductUnitId, string Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>The envelope of a list (spec/api-conventions.md section 5).</summary>
public sealed record BookingUnitItemListResponse(IReadOnlyList<BookingUnitItemResponse> Items, string? NextCursor, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalCount = null);

/// <summary>The operations of the BookingUnitItem. Each is declared once, with <c>EolentOperation</c>: the OpenAPI description and the manifest <c>operations</c> are generated from these declarations.</summary>
public static class BookingUnitItemEndpoints
{
    private const string Module = OctoEndpoints.Module;

    private const string CursorPurpose = "octo-bookingunititems";

    private static readonly ListQuerySpec Spec = new()
    {
        Sortable = ["createdAt"],
        Filterable = [new ListFilterSpec("id", ListFilterType.Uuid), new ListFilterSpec("bookingId", ListFilterType.Uuid), new ListFilterSpec("productUnitId", ListFilterType.Uuid)],
        DefaultSort = new ListSort("createdAt", Descending: true),
        Searchable = true,
    };

    /// <summary>Maps the operations of the BookingUnitItem.</summary>
    public static IEndpointRouteBuilder MapBookingUnitItemOperations(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet("/api/v1/bookingunititems", (Func<HttpContext, BookingUnitItemService, ListCursorCodec, Task<IResult>>)ListAsync)
            .RequirePermission("Octo.BookingUnitItems.Read")
            .EolentOperation(Module, "octoBookingUnitItemsList", Tenancy.TenantScoped, "BookingUnitItem", "The BookingUnitItems of the current tenant.")
            .EolentList(Spec)
            .Produces<BookingUnitItemListResponse>(StatusCodes.Status200OK);
        endpoints.MapPost("/api/v1/bookingunititems", (Func<HttpContext, BookingUnitItemService, Task<IResult>>)CreateAsync)
            .RequirePermission("Octo.BookingUnitItems.Create")
            .EolentOperation(Module, "octoBookingUnitItemsCreate", Tenancy.TenantScoped, "BookingUnitItem", "Create a BookingUnitItem.")
            .Idempotent()
            .Accepts<CreateBookingUnitItem>("application/json")
            .EmitsETag()
            .Produces<BookingUnitItemResponse>(StatusCodes.Status201Created);
        endpoints.MapGet("/api/v1/bookingunititems/{bookingunititemId}", (Func<string, HttpContext, BookingUnitItemService, Task<IResult>>)GetAsync)
            .RequirePermission("Octo.BookingUnitItems.Read")
            .EolentOperation(Module, "octoBookingUnitItemsGet", Tenancy.TenantScoped, "BookingUnitItem", "One BookingUnitItem of the current tenant.")
            .EmitsETag()
            .Produces<BookingUnitItemResponse>(StatusCodes.Status200OK);
        endpoints.MapDelete("/api/v1/bookingunititems/{bookingunititemId}", (Func<string, HttpContext, BookingUnitItemService, Task<IResult>>)DeleteAsync)
            .RequirePermission("Octo.BookingUnitItems.Delete")
            .EolentOperation(Module, "octoBookingUnitItemsDelete", Tenancy.TenantScoped, "BookingUnitItem", "Delete a BookingUnitItem.")
            .RequiresIfMatch()
            .Produces(StatusCodes.Status204NoContent);
        return endpoints;
    }

    private static BookingUnitItemResponse Show(BookingUnitItem entity) => new(entity.Id, entity.SupplierUnitId, entity.BookingId, entity.ProductUnitId, entity.Version, entity.CreatedAt, entity.UpdatedAt);

    private static async Task<IResult> CreateAsync(HttpContext context, BookingUnitItemService service)
    {
        // A body that is not JSON is a Malformed validation error (the problem-details middleware); a body that is JSON but not valid is the validator's.
        var request = await context.Request.ReadFromJsonAsync<CreateBookingUnitItem>(context.RequestAborted).ConfigureAwait(false)
            ?? throw new EolentValidationException([new ValidationItem("Eolent.Validation.Malformed")]);
        var entity = await service.CreateAsync(request, context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Created($"/api/v1/bookingunititems/{entity.Id}", Show(entity));
    }

    private static async Task<IResult> GetAsync(string bookingunititemId, HttpContext context, BookingUnitItemService service)
    {
        var entity = await service.GetRequiredAsync(ParseId(bookingunititemId), context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(Show(entity));
    }

    private static async Task<IResult> DeleteAsync(string bookingunititemId, HttpContext context, BookingUnitItemService service)
    {
        var entity = await service.GetRequiredAsync(ParseId(bookingunititemId), context.RequestAborted).ConfigureAwait(false);

        // The precondition comes before anything is deleted: a stale or missing If-Match is 412 or 428.
        context.Request.CheckIfMatch(entity);
        await service.DeleteAsync(entity, context.RequestAborted).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task<IResult> ListAsync(HttpContext context, BookingUnitItemService service, ListCursorCodec codec)
    {
        var request = ListQueryParser.Parse(context.Request, Spec);
        var sort = request.Sort[0];
        if (request.Sort.Count > 1 || sort.Property != "createdAt" || !sort.Descending)
        {
            // Newest first only; add the sorts the entity needs here and in Spec.
            throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
        }

        var filter = new BookingUnitItemFilter(Ids(request, "id"), Ids(request, "bookingId"), Ids(request, "productUnitId"));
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

            // A search has no total and its own order (by SupplierUnitId): asking for either is refused, not ignored.
            if (request.IncludeTotal)
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("includeTotal")]);
            }

            if (context.Request.Query.ContainsKey("sort"))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
            }

            var found = await service.FindAsync(text, request.Limit, context.RequestAborted).ConfigureAwait(false);
            return Results.Json(new BookingUnitItemListResponse([.. found.Select(Show)], null, null));
        }

        BookingUnitItemPosition? after = null;
        if (request.Cursor is not null)
        {
            var position = codec.Decode(CursorPurpose, request, request.Cursor);
            if (position is null || position.Count != 2 || !Guid.TryParse(position[1], out var id)
                || !DateTimeOffset.TryParse(position[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var created))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("cursor")]);
            }

            after = new BookingUnitItemPosition(created, id);
        }

        int? total = request.IncludeTotal ? await service.CountAsync(filter, context.RequestAborted).ConfigureAwait(false) : null;
        var page = await service.ListAsync(request.Limit, after, filter, context.RequestAborted).ConfigureAwait(false);
        string? next = null;
        if (page.HasMore)
        {
            var last = page.Items[^1];
            next = codec.Encode(CursorPurpose, request, [last.CreatedAt.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture), last.Id.ToString()]);
        }

        return Results.Json(new BookingUnitItemListResponse([.. page.Items.Select(Show)], next, total));
    }

    // The ids of a filter (filter[id]=a,b, or that of a reference field), or null when it is not given; the parser has already checked that each is a UUID.
    private static Guid[]? Ids(ListRequest request, string name)
        => request.Equal.TryGetValue(name, out var values) ? [.. values.Cast<Guid>()] : null;

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
