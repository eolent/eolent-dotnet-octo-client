using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Data;
using Microsoft.EntityFrameworkCore;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Infrastructure;

/// <summary>The table of the BookingUnitItem. The application's migrations create it from the combined model (modules ship no migrations).</summary>
public sealed class BookingUnitItemModel : IModuleModel
{
    /// <inheritdoc />
    public void Configure(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<BookingUnitItem>(entity =>
        {
            entity.ToTable("octo_bookingunititems");
            entity.HasKey(static e => e.Id);
            entity.Property(static e => e.Id).ValueGeneratedNever();
            entity.Property(static e => e.SupplierUnitId).HasMaxLength(CreateBookingUnitItemValidator.SupplierUnitIdLength);
            entity.Property(static e => e.BookingId);
            entity.Property(static e => e.ProductUnitId);
            entity.HasIndex(static e => new { e.TenantId, e.SupplierUnitId });
            entity.HasIndex(static e => new { e.TenantId, e.CreatedAt });
            entity.HasIndex(static e => new { e.TenantId, e.BookingId });
            entity.HasIndex(static e => new { e.TenantId, e.ProductUnitId });
        });
    }
}

/// <summary>Reads and adds rows through the application's context: the tenant filter of the data layer decides what exists.</summary>
public sealed class EfBookingUnitItemStore : IBookingUnitItemStore
{
    private readonly EolentDbContext _context;

    /// <summary>Creates the store; it lives as long as the request.</summary>
    public EfBookingUnitItemStore(EolentDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingUnitItem>> ListForBookingAsync(Guid bookingId, CancellationToken cancellationToken)
        => await _context.Set<BookingUnitItem>().AsNoTracking()
            .Where(e => e.BookingId == bookingId)
            .OrderBy(static e => e.CreatedAt).ThenBy(static e => e.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<BookingUnitItem?> GetAsync(Guid id, CancellationToken cancellationToken)
        => _context.Set<BookingUnitItem>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingUnitItem>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var wanted = ids.ToList();
        return await _context.Set<BookingUnitItem>().AsNoTracking().Where(e => wanted.Contains(e.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingUnitItem>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Lower case on both sides: typing "tick" finds "Ticket 1" (a plain Contains is case-sensitive on PostgreSQL).
        var needle = text.ToLowerInvariant();
        // The analyzers ask for a culture and for a StringComparison overload of Contains. EF Core translates neither, and the Npgsql provider does not translate ToLowerInvariant either; ToLower() becomes lower() on both sides. Test on PostgreSQL before removing this pragma.
#pragma warning disable CA1304, CA1311, CA1862
        return await _context.Set<BookingUnitItem>().AsNoTracking()
            .Where(e => e.SupplierUnitId != null && e.SupplierUnitId.ToLower().Contains(needle))
            .OrderBy(static e => e.SupplierUnitId).ThenBy(static e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <inheritdoc />
    public async Task<BookingUnitItemPage> ListAsync(int limit, BookingUnitItemPosition? after, BookingUnitItemFilter filter, CancellationToken cancellationToken)
    {
        // Keyset paging: stable under inserts, no offset to skip. The id breaks ties between items of the same instant.
        var items = Filtered(_context.Set<BookingUnitItem>().AsNoTracking(), filter);
        if (after is not null)
        {
            var (at, id) = (after.CreatedAt, after.Id);
            items = items.Where(e => e.CreatedAt < at || (e.CreatedAt == at && e.Id.CompareTo(id) < 0));
        }

        var rows = await items.OrderByDescending(static e => e.CreatedAt).ThenByDescending(static e => e.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new BookingUnitItemPage(rows.Take(limit).ToList(), rows.Count > limit);
    }

    /// <inheritdoc />
    public Task<int> CountAsync(BookingUnitItemFilter filter, CancellationToken cancellationToken) => Filtered(_context.Set<BookingUnitItem>(), filter).CountAsync(cancellationToken);

    // A filter keeps the rows that have, or in a reference field hold, one of its ids.
    private static IQueryable<BookingUnitItem> Filtered(IQueryable<BookingUnitItem> items, BookingUnitItemFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Id is { } ids)
        {
            var wanted = ids.ToList();
            items = items.Where(e => wanted.Contains(e.Id));
        }

        if (filter.BookingId is { } bookingIds)
        {
            var wanted = bookingIds.ToList();
            items = items.Where(e => wanted.Contains(e.BookingId));
        }

        if (filter.ProductUnitId is { } productUnitIds)
        {
            var wanted = productUnitIds.ToList();
            items = items.Where(e => wanted.Contains(e.ProductUnitId));
        }

        return items;
    }

    /// <inheritdoc />
    public void Add(BookingUnitItem entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Set<BookingUnitItem>().Add(entity);
    }

    /// <inheritdoc />
    public void Remove(BookingUnitItem entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Set<BookingUnitItem>().Remove(entity);
    }
}
