using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>An option of the mirror with what a refresh of its availability needs from its product.</summary>
/// <param name="OptionId">The option's id.</param>
/// <param name="OptionSupplierId">The supplier's id of the option.</param>
/// <param name="ProductSupplierId">The supplier's id of the option's product.</param>
/// <param name="TimeZone">The product's IANA time zone, or null.</param>
public sealed record AvailabilityTarget(Guid OptionId, string OptionSupplierId, string ProductSupplierId, string? TimeZone);

/// <summary>The persistence of the availability refresh. The Infrastructure layer implements it.</summary>
public interface IAvailabilityMirrorStore
{
    /// <summary>The option with its product's ids and time zone, or null when the current tenant has no such option.</summary>
    Task<AvailabilityTarget?> GetTargetAsync(Guid optionId, CancellationToken cancellationToken);

    /// <summary>The ids of every option of the current tenant.</summary>
    Task<IReadOnlyList<Guid>> ListOptionIdsAsync(CancellationToken cancellationToken);

    /// <summary>The option's slots on the local dates <paramref name="firstDate" /> to <paramref name="lastDate" /> (both included), tracked.</summary>
    Task<IReadOnlyList<AvailabilitySlot>> LoadWindowAsync(Guid optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken);

    /// <summary>Starts tracking a new slot.</summary>
    void Add(AvailabilitySlot entity);

    /// <summary>Marks a slot for removal.</summary>
    void Remove(AvailabilitySlot entity);
}
