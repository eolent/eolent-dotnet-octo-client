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

    /// <summary>The uuid sent to the supplier: made with the draft, never changed.</summary>
    public Guid Uuid { get; set; }

    /// <summary>Our state (<see cref="BookingStatus" />); only <see cref="BookingStateMachine" /> moves it.</summary>
    public string Status { get; set; } = BookingStatus.Draft;

    /// <summary>The supplierStatus.</summary>
    public string? SupplierStatus { get; set; }

    /// <summary>The supplierReference.</summary>
    public string? SupplierReference { get; set; }

    /// <summary>The availabilitySlotId.</summary>
    public Guid AvailabilitySlotId { get; set; }

    /// <summary>The option of the slot (ours), kept so that the unit items can be checked against it after the slot is refreshed away.</summary>
    public Guid ProductOptionId { get; set; }

    /// <summary>The availabilityId.</summary>
    public string? AvailabilityId { get; set; }

    /// <summary>The supplierProductId.</summary>
    public string? SupplierProductId { get; set; }

    /// <summary>The supplierOptionId.</summary>
    public string? SupplierOptionId { get; set; }

    /// <summary>The utcExpiresAt.</summary>
    public DateTimeOffset? UtcExpiresAt { get; set; }

    /// <summary>The fullName.</summary>
    public string? FullName { get; set; }

    /// <summary>The emailAddress.</summary>
    public string? EmailAddress { get; set; }

    /// <summary>The lastError.</summary>
    public string? LastError { get; set; }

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
