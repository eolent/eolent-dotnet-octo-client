using System;
using Eolent.Kernel.Audit;
using Eolent.Kernel.Domain;
using Eolent.Kernel.Tenants;

namespace OctoClient.Octo.Domain;

/// <summary>The ProductOption of the Octo module. It is tenant-scoped, so the data layer isolates its rows by tenant, and versioned, so a change must say which version it is based on.</summary>
public sealed class ProductOption : ITenantScoped, IVersioned
{
    /// <summary>The identifier, a UUIDv7 from <c>IIdGenerator</c>.</summary>
    public Guid Id { get; set; }

    /// <summary>The tenant the row belongs to; the data layer stamps it and never lets it change.</summary>
    public Guid TenantId { get; set; }

    /// <summary>The name.</summary>
    public string? Name { get; set; }

    /// <summary>The supplierId.</summary>
    public string SupplierId { get; set; } = string.Empty;

    /// <summary>The productId.</summary>
    public Guid ProductId { get; set; }

    /// <summary>The internalName.</summary>
    public string? InternalName { get; set; }

    /// <summary>The isDefault.</summary>
    public bool? IsDefault { get; set; }

    /// <summary>When the row was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The concurrency token and the version the API shows; the data layer sets it on every change. Not audited: it changes with every change.</summary>
    [AuditIgnore]
    public string Version { get; set; } = string.Empty;

    /// <summary>Bookkeeping that changes with every change: kept out of the change sets of the audit entries.</summary>
    [AuditIgnore]
    public DateTimeOffset UpdatedAt { get; set; }
}
