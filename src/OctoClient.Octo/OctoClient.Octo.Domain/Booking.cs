using System;
using Eolent.Kernel.Audit;
using Eolent.Kernel.Domain;
using Eolent.Kernel.Tenants;

namespace OctoClient.Octo.Domain;

/// <summary>The Booking of the Octo module. It is tenant-scoped, so the data layer isolates its rows by tenant, and versioned, so a change must say which version it is based on.</summary>
public sealed class Booking : ITenantScoped, IVersioned
{
    /// <summary>The identifier, a UUIDv7 from <c>IIdGenerator</c>.</summary>
    public Guid Id { get; set; }

    /// <summary>The tenant the row belongs to; the data layer stamps it and never lets it change.</summary>
    public Guid TenantId { get; set; }

    /// <summary>The resellerReference.</summary>
    public string? ResellerReference { get; set; }

    /// <summary>The availabilitySlotId.</summary>
    public Guid AvailabilitySlotId { get; set; }

    /// <summary>The uuid.</summary>
    public string? Uuid { get; set; }

    /// <summary>The status.</summary>
    public string? Status { get; set; }

    /// <summary>The supplierStatus.</summary>
    public string? SupplierStatus { get; set; }

    /// <summary>The supplierReference.</summary>
    public string? SupplierReference { get; set; }

    /// <summary>The utcExpiresAt.</summary>
    public DateTimeOffset? UtcExpiresAt { get; set; }

    /// <summary>The lastError.</summary>
    public string? LastError { get; set; }

    /// <summary>The contactFullName.</summary>
    public string? ContactFullName { get; set; }

    /// <summary>The contactEmailAddress.</summary>
    public string? ContactEmailAddress { get; set; }

    /// <summary>The readBackAttempts.</summary>
    public int? ReadBackAttempts { get; set; }

    /// <summary>The nextReadBackAt.</summary>
    public DateTimeOffset? NextReadBackAt { get; set; }

    /// <summary>When the row was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The concurrency token and the version the API shows; the data layer sets it on every change. Not audited: it changes with every change.</summary>
    [AuditIgnore]
    public string Version { get; set; } = string.Empty;

    /// <summary>Bookkeeping that changes with every change: kept out of the change sets of the audit entries.</summary>
    [AuditIgnore]
    public DateTimeOffset UpdatedAt { get; set; }
}
