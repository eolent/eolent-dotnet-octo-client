using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OctoClient.Octo.Contracts;

/// <summary>What another module learns about a BookingUnitItem: the facts it may keep a copy of in an issued document (ADR 0009, rule 4).</summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">What names the row (its SupplierUnitId).</param>
public sealed record BookingUnitItemInfo(Guid Id, string Name);

/// <summary>
/// The lookups other modules use instead of reading this module's tables (ADR 0009, rule 2): get by id, get many by ids, search. A module that stores an id of this module declares it under
/// <c>dependencies</c> in its manifest. The lookup returns only what the current tenant owns.
/// </summary>
public interface IBookingUnitItemLookup
{
    /// <summary>The most ids <see cref="GetManyAsync"/> accepts and the most items <see cref="SearchAsync"/> returns: a larger request is refused, so no caller hands the database an unbounded query.</summary>
    public const int MaxItems = 200;

    /// <summary>One row by id, or null when the current tenant has none.</summary>
    Task<BookingUnitItemInfo?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The rows with these ids (at most <see cref="MaxItems"/> ids); an id the current tenant does not own is left out.</summary>
    Task<IReadOnlyList<BookingUnitItemInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The rows whose SupplierUnitId contains the text (the case does not matter), at most <paramref name="limit"/> (1 to <see cref="MaxItems"/>).</summary>
    Task<IReadOnlyList<BookingUnitItemInfo>> SearchAsync(string text, int limit, CancellationToken cancellationToken);
}
