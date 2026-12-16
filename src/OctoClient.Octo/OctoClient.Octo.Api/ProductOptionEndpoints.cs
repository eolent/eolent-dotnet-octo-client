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

/// <summary>A ProductOption as the API shows it: <c>id</c>, <c>createdAt</c> and <c>updatedAt</c> are on every persisted resource (spec/api-conventions.md section 4); <c>version</c> is the concurrency token.</summary>
public sealed record ProductOptionResponse(Guid Id, string? Name, string SupplierId, Guid ProductId, string? InternalName, bool? IsDefault, string Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>The body of a refresh of an option's availability: the window in days, or null for the setting <c>Octo.Availability.Days</c>.</summary>
public sealed record RefreshAvailabilityRequest(int? Days);

/// <summary>What a refresh of an option's availability left: the number of slots in the window.</summary>
public sealed record RefreshAvailabilityResponse(int Slots);

/// <summary>The envelope of a list (spec/api-conventions.md section 5).</summary>
public sealed record ProductOptionListResponse(IReadOnlyList<ProductOptionResponse> Items, string? NextCursor, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalCount = null);

/// <summary>The operations of the ProductOption. Each is declared once, with <c>EolentOperation</c>: the OpenAPI description and the manifest <c>operations</c> are generated from these declarations.</summary>
public static class ProductOptionEndpoints
{
    private const string Module = OctoEndpoints.Module;

    private const string CursorPurpose = "octo-productoptions";

    private static readonly ListQuerySpec Spec = new()
    {
        Sortable = ["createdAt"],
        Filterable = [new ListFilterSpec("id", ListFilterType.Uuid), new ListFilterSpec("productId", ListFilterType.Uuid)],
        DefaultSort = new ListSort("createdAt", Descending: true),
        Searchable = true,
    };

    /// <summary>Maps the operations of the ProductOption.</summary>
    public static IEndpointRouteBuilder MapProductOptionOperations(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet("/api/v1/productoptions", (Func<HttpContext, ProductOptionService, ListCursorCodec, Task<IResult>>)ListAsync)
            .RequirePermission("Octo.ProductOptions.Read")
            .EolentOperation(Module, "octoProductOptionsList", Tenancy.TenantScoped, "ProductOption", "The ProductOptions of the current tenant.")
            .EolentList(Spec)
            .Produces<ProductOptionListResponse>(StatusCodes.Status200OK);
        endpoints.MapGet("/api/v1/productoptions/{productoptionId}", (Func<string, HttpContext, ProductOptionService, Task<IResult>>)GetAsync)
            .RequirePermission("Octo.ProductOptions.Read")
            .EolentOperation(Module, "octoProductOptionsGet", Tenancy.TenantScoped, "ProductOption", "One ProductOption of the current tenant.")
            .EmitsETag()
            .Produces<ProductOptionResponse>(StatusCodes.Status200OK);
        endpoints.MapPost("/api/v1/productoptions/{productoptionId}/actions/refresh-availability", (Func<string, RefreshAvailabilityRequest?, HttpContext, AvailabilityRefreshService, Task<IResult>>)RefreshAvailabilityAsync)
            .RequirePermission("Octo.AvailabilitySlots.Refresh")
            .EolentOperation(Module, "octoProductOptionsRefreshAvailability", Tenancy.TenantScoped, "AvailabilitySlot", "Reads the option's availability from the supplier for the product's today and the days after it (days, default the setting Octo.Availability.Days) and replaces the option's slots in that window. 409 when the supplier fails; the slots then stay as they were.")
            .Accepts<RefreshAvailabilityRequest>("application/json")
            .Produces<RefreshAvailabilityResponse>(StatusCodes.Status200OK);
        return endpoints;
    }

    // The body is optional: no body, or no days, is the window of the setting.
    private static async Task<IResult> RefreshAvailabilityAsync(string productoptionId, RefreshAvailabilityRequest? body, HttpContext context, AvailabilityRefreshService service)
    {
        var slots = await service.RefreshAsync(ParseId(productoptionId), body?.Days, context.RequestAborted).ConfigureAwait(false);
        return Results.Ok(new RefreshAvailabilityResponse(slots));
    }

    private static ProductOptionResponse Show(ProductOption entity) => new(entity.Id, entity.Name, entity.SupplierId, entity.ProductId, entity.InternalName, entity.IsDefault, entity.Version, entity.CreatedAt, entity.UpdatedAt);

    private static async Task<IResult> GetAsync(string productoptionId, HttpContext context, ProductOptionService service)
    {
        var entity = await service.GetRequiredAsync(ParseId(productoptionId), context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(Show(entity));
    }

    private static async Task<IResult> ListAsync(HttpContext context, ProductOptionService service, ListCursorCodec codec)
    {
        var request = ListQueryParser.Parse(context.Request, Spec);
        var sort = request.Sort[0];
        if (request.Sort.Count > 1 || sort.Property != "createdAt" || !sort.Descending)
        {
            // Newest first only; add the sorts the entity needs here and in Spec.
            throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
        }

        var filter = new ProductOptionFilter(Ids(request, "id"), Ids(request, "productId"));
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
            return Results.Json(new ProductOptionListResponse([.. found.Select(Show)], null, null));
        }

        ProductOptionPosition? after = null;
        if (request.Cursor is not null)
        {
            var position = codec.Decode(CursorPurpose, request, request.Cursor);
            if (position is null || position.Count != 2 || !Guid.TryParse(position[1], out var id)
                || !DateTimeOffset.TryParse(position[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var created))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("cursor")]);
            }

            after = new ProductOptionPosition(created, id);
        }

        int? total = request.IncludeTotal ? await service.CountAsync(filter, context.RequestAborted).ConfigureAwait(false) : null;
        var page = await service.ListAsync(request.Limit, after, filter, context.RequestAborted).ConfigureAwait(false);
        string? next = null;
        if (page.HasMore)
        {
            var last = page.Items[^1];
            next = codec.Encode(CursorPurpose, request, [last.CreatedAt.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture), last.Id.ToString()]);
        }

        return Results.Json(new ProductOptionListResponse([.. page.Items.Select(Show)], next, total));
    }

    // The ids of a filter (filter[id]=a,b, or that of a reference field), or null when it is not given; the parser has already checked that each is a UUID.
    private static Guid[]? Ids(ListRequest request, string name)
        => request.Equal.TryGetValue(name, out var values) ? [.. values.Cast<Guid>()] : null;

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
