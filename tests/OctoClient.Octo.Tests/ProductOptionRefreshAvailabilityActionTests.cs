using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The action refresh-availability of a ProductOption over HTTP: a person who holds Octo.ProductOptions.RefreshAvailability runs it, a person without it is refused, and another tenant's row is not found.</summary>
public sealed class ProductOptionRefreshAvailabilityActionTests
{
    // A ProductOption of the tenant, added through the data layer.
    private static async Task<Guid> AddAsync(OctoApiHost host, Guid tenant)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var productId = Guid.CreateVersion7();
        await host.InTenantAsync(tenant, context =>
        {
            context.Set<Product>().Add(new Product { Id = productId, SupplierId = "p-" + productId, Name = "Tour", TimeZone = "Europe/Prague", CreatedAt = now, UpdatedAt = now });
            context.Set<ProductOption>().Add(new ProductOption { Id = id, ProductId = productId, SupplierId = "o", Name = "Default", CreatedAt = now, UpdatedAt = now });
        });
        return id;
    }

    [Fact]
    public async Task A_person_with_the_permission_runs_the_action_on_a_productoption()
    {
        await using var host = new OctoApiHost();
        var id = await AddAsync(host, OctoApiHost.TenantA);
        using var client = host.Client(OctoApiHost.AdminA, OctoApiHost.TenantA);
        using var response = await client.PostAsync(new Uri($"/api/v1/productoptions/{id}/actions/refresh-availability", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?> { ["days"] = 1 }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await OctoApiHost.ReadAsync(response)).GetProperty("slots").GetInt32());
    }

    [Fact]
    public async Task A_person_without_the_permission_is_refused()
    {
        await using var host = new OctoApiHost();
        var id = await AddAsync(host, OctoApiHost.TenantA);
        using var client = host.Client(OctoApiHost.NoRoleA, OctoApiHost.TenantA);
        using var response = await client.PostAsync(new Uri($"/api/v1/productoptions/{id}/actions/refresh-availability", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?> { ["days"] = 1 }));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Another_tenant_does_not_find_the_productoption()
    {
        await using var host = new OctoApiHost();
        var id = await AddAsync(host, OctoApiHost.TenantA);
        using var client = host.Client(OctoApiHost.AdminB, OctoApiHost.TenantB);
        using var response = await client.PostAsync(new Uri($"/api/v1/productoptions/{id}/actions/refresh-availability", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?> { ["days"] = 1 }));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
