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

/// <summary>A AvailabilitySlot as the API shows it: <c>id</c>, <c>createdAt</c> and <c>updatedAt</c> are on every persisted resource (spec/api-conventions.md section 4); <c>version</c> is the concurrency token.</summary>
public sealed record AvailabilitySlotResponse(Guid Id, string SupplierId, Guid ProductOptionId, DateOnly LocalDate, string LocalDateTimeStart, string? LocalDateTimeEnd, bool? AllDay, bool? Available, string Status, int? Vacancies, int? Capacity, string Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>The envelope of a list (spec/api-conventions.md section 5).</summary>
public sealed record AvailabilitySlotListResponse(IReadOnlyList<AvailabilitySlotResponse> Items, string? NextCursor, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalCount = null);

/// <summary>The operations of the AvailabilitySlot. Each is declared once, with <c>EolentOperation</c>: the OpenAPI description and the manifest <c>operations</c> are generated from these declarations.</summary>
public static class AvailabilitySlotEndpoints
{
    private const string Module = OctoEndpoints.Module;

    private const string CursorPurpose = "octo-availabilityslots";

    private static readonly ListQuerySpec Spec = new()
    {
        Sortable = ["createdAt"],
        Filterable = [new ListFilterSpec("id", ListFilterType.Uuid), new ListFilterSpec("productOptionId", ListFilterType.Uuid)],
        DefaultSort = new ListSort("createdAt", Descending: true),
        Searchable = true,
    };

    /// <summary>Maps the operations of the AvailabilitySlot.</summary>
    public static IEndpointRouteBuilder MapAvailabilitySlotOperations(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet("/api/v1/availabilityslots", (Func<HttpContext, AvailabilitySlotService, ListCursorCodec, Task<IResult>>)ListAsync)
            .RequirePermission("Octo.AvailabilitySlots.Read")
            .EolentOperation(Module, "octoAvailabilitySlotsList", Tenancy.TenantScoped, "AvailabilitySlot", "The AvailabilitySlots of the current tenant.")
            .EolentList(Spec)
            .Produces<AvailabilitySlotListResponse>(StatusCodes.Status200OK);
        endpoints.MapGet("/api/v1/availabilityslots/{availabilityslotId}", (Func<string, HttpContext, AvailabilitySlotService, Task<IResult>>)GetAsync)
            .RequirePermission("Octo.AvailabilitySlots.Read")
            .EolentOperation(Module, "octoAvailabilitySlotsGet", Tenancy.TenantScoped, "AvailabilitySlot", "One AvailabilitySlot of the current tenant.")
            .EmitsETag()
            .Produces<AvailabilitySlotResponse>(StatusCodes.Status200OK);
        return endpoints;
    }

    private static AvailabilitySlotResponse Show(AvailabilitySlot entity) => new(entity.Id, entity.SupplierId, entity.ProductOptionId, entity.LocalDate, entity.LocalDateTimeStart, entity.LocalDateTimeEnd, entity.AllDay, entity.Available, entity.Status, entity.Vacancies, entity.Capacity, entity.Version, entity.CreatedAt, entity.UpdatedAt);

    private static async Task<IResult> GetAsync(string availabilityslotId, HttpContext context, AvailabilitySlotService service)
    {
        var entity = await service.GetRequiredAsync(ParseId(availabilityslotId), context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(Show(entity));
    }

    private static async Task<IResult> ListAsync(HttpContext context, AvailabilitySlotService service, ListCursorCodec codec)
    {
        var request = ListQueryParser.Parse(context.Request, Spec);
        var sort = request.Sort[0];
        if (request.Sort.Count > 1 || sort.Property != "createdAt" || !sort.Descending)
        {
            // Newest first only; add the sorts the entity needs here and in Spec.
            throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
        }

        var filter = new AvailabilitySlotFilter(Ids(request, "id"), Ids(request, "productOptionId"));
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

            // A search has no total and its own order (by SupplierId): asking for either is refused, not ignored.
            if (request.IncludeTotal)
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("includeTotal")]);
            }

            if (context.Request.Query.ContainsKey("sort"))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
            }

            var found = await service.FindAsync(text, request.Limit, context.RequestAborted).ConfigureAwait(false);
            return Results.Json(new AvailabilitySlotListResponse([.. found.Select(Show)], null, null));
        }

        AvailabilitySlotPosition? after = null;
        if (request.Cursor is not null)
        {
            var position = codec.Decode(CursorPurpose, request, request.Cursor);
            if (position is null || position.Count != 2 || !Guid.TryParse(position[1], out var id)
                || !DateTimeOffset.TryParse(position[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var created))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("cursor")]);
            }

            after = new AvailabilitySlotPosition(created, id);
        }

        int? total = request.IncludeTotal ? await service.CountAsync(filter, context.RequestAborted).ConfigureAwait(false) : null;
        var page = await service.ListAsync(request.Limit, after, filter, context.RequestAborted).ConfigureAwait(false);
        string? next = null;
        if (page.HasMore)
        {
            var last = page.Items[^1];
            next = codec.Encode(CursorPurpose, request, [last.CreatedAt.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture), last.Id.ToString()]);
        }

        return Results.Json(new AvailabilitySlotListResponse([.. page.Items.Select(Show)], next, total));
    }

    // The ids of a filter (filter[id]=a,b, or that of a reference field), or null when it is not given; the parser has already checked that each is a UUID.
    private static Guid[]? Ids(ListRequest request, string name)
        => request.Equal.TryGetValue(name, out var values) ? [.. values.Cast<Guid>()] : null;

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
