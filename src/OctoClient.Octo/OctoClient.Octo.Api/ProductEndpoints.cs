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

/// <summary>A Product as the API shows it: <c>id</c>, <c>createdAt</c> and <c>updatedAt</c> are on every persisted resource (spec/api-conventions.md section 4); <c>version</c> is the concurrency token.</summary>
public sealed record ProductResponse(Guid Id, string Name, string SupplierId, string? InternalName, string? TimeZone, string? DefaultCurrency, string? AvailabilityType, string Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>What a product sync changed.</summary>
public sealed record ProductSyncResponse(int Added, int Updated, int Removed);

/// <summary>The envelope of a list (spec/api-conventions.md section 5).</summary>
public sealed record ProductListResponse(IReadOnlyList<ProductResponse> Items, string? NextCursor, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalCount = null);

/// <summary>The operations of the Product. Each is declared once, with <c>EolentOperation</c>: the OpenAPI description and the manifest <c>operations</c> are generated from these declarations.</summary>
public static class ProductEndpoints
{
    private const string Module = OctoEndpoints.Module;

    private const string CursorPurpose = "octo-products";

    private static readonly ListQuerySpec Spec = new()
    {
        Sortable = ["createdAt"],
        Filterable = [new ListFilterSpec("id", ListFilterType.Uuid)],
        DefaultSort = new ListSort("createdAt", Descending: true),
        Searchable = true,
    };

    /// <summary>Maps the operations of the Product.</summary>
    public static IEndpointRouteBuilder MapProductOperations(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet("/api/v1/products", (Func<HttpContext, ProductService, ListCursorCodec, Task<IResult>>)ListAsync)
            .RequirePermission("Octo.Products.Read")
            .EolentOperation(Module, "octoProductsList", Tenancy.TenantScoped, "Product", "The Products of the current tenant.")
            .EolentList(Spec)
            .Produces<ProductListResponse>(StatusCodes.Status200OK);
        endpoints.MapGet("/api/v1/products/{productId}", (Func<string, HttpContext, ProductService, Task<IResult>>)GetAsync)
            .RequirePermission("Octo.Products.Read")
            .EolentOperation(Module, "octoProductsGet", Tenancy.TenantScoped, "Product", "One Product of the current tenant.")
            .EmitsETag()
            .Produces<ProductResponse>(StatusCodes.Status200OK);
        endpoints.MapPost("/api/v1/products/actions/sync", (Func<HttpContext, ProductSyncService, Task<IResult>>)SyncAsync)
            .RequirePermission("Octo.Products.Sync")
            .EolentOperation(Module, "octoProductsSync", Tenancy.TenantScoped, "Product", "Runs the product sync with the supplier now: adds, updates and removes products with their options and units. 409 when the supplier fails; the mirror then stays as it was.")
            .Produces<ProductSyncResponse>(StatusCodes.Status200OK);
        return endpoints;
    }

    private static async Task<IResult> SyncAsync(HttpContext context, ProductSyncService sync)
    {
        var result = await sync.SyncAsync(context.RequestAborted).ConfigureAwait(false);
        return Results.Ok(new ProductSyncResponse(result.Added, result.Updated, result.Removed));
    }

    private static ProductResponse Show(Product entity) => new(entity.Id, entity.Name, entity.SupplierId, entity.InternalName, entity.TimeZone, entity.DefaultCurrency, entity.AvailabilityType, entity.Version, entity.CreatedAt, entity.UpdatedAt);

    private static async Task<IResult> GetAsync(string productId, HttpContext context, ProductService service)
    {
        var entity = await service.GetRequiredAsync(ParseId(productId), context.RequestAborted).ConfigureAwait(false);
        context.Response.SetETag(entity);
        return Results.Ok(Show(entity));
    }

    private static async Task<IResult> ListAsync(HttpContext context, ProductService service, ListCursorCodec codec)
    {
        var request = ListQueryParser.Parse(context.Request, Spec);
        var sort = request.Sort[0];
        if (request.Sort.Count > 1 || sort.Property != "createdAt" || !sort.Descending)
        {
            // Newest first only; add the sorts the entity needs here and in Spec.
            throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
        }

        var filter = new ProductFilter(Ids(request, "id"));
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

            // A search has no total and its own order (by Name): asking for either is refused, not ignored.
            if (request.IncludeTotal)
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("includeTotal")]);
            }

            if (context.Request.Query.ContainsKey("sort"))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("sort")]);
            }

            var found = await service.FindAsync(text, request.Limit, context.RequestAborted).ConfigureAwait(false);
            return Results.Json(new ProductListResponse([.. found.Select(Show)], null, null));
        }

        ProductPosition? after = null;
        if (request.Cursor is not null)
        {
            var position = codec.Decode(CursorPurpose, request, request.Cursor);
            if (position is null || position.Count != 2 || !Guid.TryParse(position[1], out var id)
                || !DateTimeOffset.TryParse(position[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var created))
            {
                throw new EolentValidationException([ValidationItem.InvalidParameter("cursor")]);
            }

            after = new ProductPosition(created, id);
        }

        int? total = request.IncludeTotal ? await service.CountAsync(filter, context.RequestAborted).ConfigureAwait(false) : null;
        var page = await service.ListAsync(request.Limit, after, filter, context.RequestAborted).ConfigureAwait(false);
        string? next = null;
        if (page.HasMore)
        {
            var last = page.Items[^1];
            next = codec.Encode(CursorPurpose, request, [last.CreatedAt.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture), last.Id.ToString()]);
        }

        return Results.Json(new ProductListResponse([.. page.Items.Select(Show)], next, total));
    }

    // The ids of a filter (filter[id]=a,b, or that of a reference field), or null when it is not given; the parser has already checked that each is a UUID.
    private static Guid[]? Ids(ListRequest request, string name)
        => request.Equal.TryGetValue(name, out var values) ? [.. values.Cast<Guid>()] : null;

    // An id that is not a UUID names nothing, like an id of another tenant: the same 404.
    private static Guid ParseId(string text) => Guid.TryParse(text, out var id) ? id : throw EolentException.NotFound();
}
