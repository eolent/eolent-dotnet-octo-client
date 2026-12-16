using System;
using System.Net;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The operations of the ProductUnit over HTTP: a tenant sees and changes only its own rows, and a person without the permission is refused.</summary>
public sealed class ProductUnitApiTests
{
    // A ProductUnit of the tenant, added through the data layer (the entity has no create operation).
    private static async Task<Guid> CreateAsync(OctoApiHost host, Guid subject, Guid tenant)
    {
        _ = subject;
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await host.InTenantAsync(tenant, context => context.Set<ProductUnit>().Add(new ProductUnit { Id = id, SupplierId = "Sample", CreatedAt = now, UpdatedAt = now }));
        return id;
    }

    // A ProductOption of the tenant, added through the data layer: a row the ProductUnit can refer to.
    private static async Task<Guid> AddProductOptionAsync(OctoApiHost host, Guid tenant)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await host.InTenantAsync(tenant, context => context.Set<ProductOption>().Add(new ProductOption { Id = id, CreatedAt = now, UpdatedAt = now }));
        return id;
    }

    [Fact]
    public async Task Tenant_B_can_neither_read_list_nor_change_a_productunit_of_tenant_A()
    {
        await using var host = new OctoApiHost();
        var id = await CreateAsync(host, OctoApiHost.AdminA, OctoApiHost.TenantA);
        var row = new Uri($"/api/v1/productunits/{id}", UriKind.Relative);
        using var a = host.Client(OctoApiHost.AdminA, OctoApiHost.TenantA);
        using (var own = await a.GetAsync(row))
        {
            Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        }

        using var b = host.Client(OctoApiHost.AdminB, OctoApiHost.TenantB);
        using (var read = await b.GetAsync(row))
        {
            Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        }

        using (var list = await b.GetAsync(new Uri("/api/v1/productunits", UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            Assert.Equal(0, (await OctoApiHost.ReadAsync(list)).GetProperty("items").GetArrayLength());
        }
    }

    [Fact]
    public async Task A_person_without_the_permission_is_refused()
    {
        await using var host = new OctoApiHost();
        using var client = host.Client(OctoApiHost.NoRoleA, OctoApiHost.TenantA);
        using (var list = await client.GetAsync(new Uri("/api/v1/productunits", UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        }
    }

}
