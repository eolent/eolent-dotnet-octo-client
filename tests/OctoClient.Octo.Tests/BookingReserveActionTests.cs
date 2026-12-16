using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Tests;

/// <summary>The action reserve of a Booking over HTTP: a person who holds Octo.Bookings.Reserve runs it, a person without it is refused, and another tenant's row is not found.</summary>
public sealed class BookingReserveActionTests
{
    // A Booking of the tenant, added through the data layer.
    private static async Task<Guid> AddAsync(OctoApiHost host, Guid tenant)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var (productId, optionId, slotId) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        await host.InTenantAsync(tenant, context =>
        {
            context.Set<Product>().Add(new Product { Id = productId, SupplierId = "p-" + productId, Name = "Tour", CreatedAt = now, UpdatedAt = now });
            context.Set<ProductOption>().Add(new ProductOption { Id = optionId, ProductId = productId, SupplierId = "o", Name = "Default", CreatedAt = now, UpdatedAt = now });
            context.Set<AvailabilitySlot>().Add(new AvailabilitySlot { Id = slotId, ProductOptionId = optionId, SupplierId = "a", LocalDateTimeStart = "2026-12-20T09:00:00+01:00", CreatedAt = now, UpdatedAt = now });
            context.Set<Booking>().Add(new Booking { Id = id, Uuid = id.ToString(), Status = "Draft", AvailabilitySlotId = slotId, CreatedAt = now, UpdatedAt = now });
        });
        return id;
    }

    [Fact]
    public async Task A_person_with_the_permission_runs_the_action_on_a_booking()
    {
        await using var host = new OctoApiHost();
        var id = await AddAsync(host, OctoApiHost.TenantA);
        using var client = host.Client(OctoApiHost.AdminA, OctoApiHost.TenantA);
        using var response = await client.PostAsync(new Uri($"/api/v1/bookings/{id}/actions/reserve", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?>()));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, (await OctoApiHost.ReadAsync(response)).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task A_person_without_the_permission_is_refused()
    {
        await using var host = new OctoApiHost();
        var id = await AddAsync(host, OctoApiHost.TenantA);
        using var client = host.Client(OctoApiHost.NoRoleA, OctoApiHost.TenantA);
        using var response = await client.PostAsync(new Uri($"/api/v1/bookings/{id}/actions/reserve", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?>()));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Another_tenant_does_not_find_the_booking()
    {
        await using var host = new OctoApiHost();
        var id = await AddAsync(host, OctoApiHost.TenantA);
        using var client = host.Client(OctoApiHost.AdminB, OctoApiHost.TenantB);
        using var response = await client.PostAsync(new Uri($"/api/v1/bookings/{id}/actions/reserve", UriKind.Relative), OctoApiHost.Json(new Dictionary<string, object?>()));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
