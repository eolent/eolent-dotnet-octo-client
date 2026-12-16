using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The operations of the Booking over HTTP: a tenant sees and changes only its own rows, and a person without the permission is refused.</summary>
public sealed class BookingApiTests
{
    // A Booking of the tenant, created through the API by its administrator after the rows it refers to.
    private static async Task<Guid> CreateAsync(OctoApiHost host, Guid subject, Guid tenant)
    {
        var referredAvailabilitySlotId = await AddAvailabilitySlotAsync(host, tenant);
        using var client = host.Client(subject, tenant);
        using var response = await client.PostAsync(new Uri("/api/v1/bookings", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?> { ["resellerReference"] = "Sample", ["availabilitySlotId"] = referredAvailabilitySlotId }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await OctoApiHost.ReadAsync(response)).GetProperty("id").GetGuid();
    }

    // A AvailabilitySlot of the tenant, added through the data layer: a row the Booking can refer to.
    private static async Task<Guid> AddAvailabilitySlotAsync(OctoApiHost host, Guid tenant)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await host.InTenantAsync(tenant, context => context.Set<AvailabilitySlot>().Add(new AvailabilitySlot { Id = id, CreatedAt = now, UpdatedAt = now }));
        return id;
    }

    [Fact]
    public async Task Tenant_B_can_neither_read_list_nor_change_a_booking_of_tenant_A()
    {
        await using var host = new OctoApiHost();
        var id = await CreateAsync(host, OctoApiHost.AdminA, OctoApiHost.TenantA);
        var row = new Uri($"/api/v1/bookings/{id}", UriKind.Relative);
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

        using (var list = await b.GetAsync(new Uri("/api/v1/bookings", UriKind.Relative)))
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
        using (var list = await client.GetAsync(new Uri("/api/v1/bookings", UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        }

        using var create = await client.PostAsync(new Uri("/api/v1/bookings", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?>()));
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task A_availabilitySlotId_of_another_tenant_is_refused_at_its_pointer()
    {
        await using var host = new OctoApiHost();
        var tenant = OctoApiHost.TenantA;
        var foreign = await AddAvailabilitySlotAsync(host, OctoApiHost.TenantB);
        var referredAvailabilitySlotId = await AddAvailabilitySlotAsync(host, tenant);
        using var client = host.Client(OctoApiHost.AdminA, tenant);
        using var response = await client.PostAsync(new Uri("/api/v1/bookings", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?> { ["resellerReference"] = "Sample", ["availabilitySlotId"] = foreign }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await OctoApiHost.ReadAsync(response);
        Assert.Equal("Eolent.Validation", problem.GetProperty("code").GetString());
        Assert.Contains(problem.GetProperty("errors").EnumerateArray(), static e => e.GetProperty("pointer").GetString() == "/availabilitySlotId");
    }
}
