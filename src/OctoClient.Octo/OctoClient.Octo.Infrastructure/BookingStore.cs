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

/// <summary>The table of the Booking. The application's migrations create it from the combined model (modules ship no migrations).</summary>
public sealed class BookingModel : IModuleModel
{
    /// <inheritdoc />
    public void Configure(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<Booking>(entity =>
        {
            entity.ToTable("octo_bookings");
            entity.HasKey(static e => e.Id);
            entity.Property(static e => e.Id).ValueGeneratedNever();
            entity.Property(static e => e.ResellerReference).HasMaxLength(CreateBookingValidator.ResellerReferenceLength);
            entity.Property(static e => e.Uuid);
            entity.Property(static e => e.Status).HasMaxLength(CreateBookingValidator.StatusLength).IsRequired();
            entity.Property(static e => e.SupplierStatus).HasMaxLength(CreateBookingValidator.SupplierStatusLength);
            entity.Property(static e => e.SupplierReference).HasMaxLength(CreateBookingValidator.SupplierReferenceLength);
            entity.Property(static e => e.AvailabilitySlotId);
            entity.Property(static e => e.ProductOptionId);
            entity.Property(static e => e.AvailabilityId).HasMaxLength(CreateBookingValidator.AvailabilityIdLength);
            entity.Property(static e => e.SupplierProductId).HasMaxLength(CreateBookingValidator.SupplierProductIdLength);
            entity.Property(static e => e.SupplierOptionId).HasMaxLength(CreateBookingValidator.SupplierOptionIdLength);
            entity.Property(static e => e.UtcExpiresAt);
            entity.Property(static e => e.FullName).HasMaxLength(CreateBookingValidator.FullNameLength);
            entity.Property(static e => e.EmailAddress).HasMaxLength(CreateBookingValidator.EmailAddressLength);
            entity.Property(static e => e.LastError).HasMaxLength(CreateBookingValidator.LastErrorLength);
            entity.Property(static e => e.ReadBackAttempts);
            entity.Property(static e => e.NextReadBackAt);
            entity.HasIndex(static e => new { e.TenantId, e.ResellerReference });
            entity.HasIndex(static e => new { e.TenantId, e.CreatedAt });
            entity.HasIndex(static e => new { e.TenantId, e.AvailabilitySlotId });

            // The uuid sent to the supplier names one booking; the read-back job looks for the Unknown ones that are due.
            entity.HasIndex(static e => new { e.TenantId, e.Uuid }).IsUnique();
            entity.HasIndex(static e => new { e.TenantId, e.Status, e.NextReadBackAt });
        });
    }
}

/// <summary>Reads and adds rows through the application's context: the tenant filter of the data layer decides what exists.</summary>
public sealed class EfBookingStore : IBookingStore
{
    private readonly EolentDbContext _context;

    /// <summary>Creates the store; it lives as long as the request.</summary>
    public EfBookingStore(EolentDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListDueForReadBackAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
        => await _context.Set<Booking>().AsNoTracking()
            .Where(e => e.Status == BookingStatus.Unknown && (e.NextReadBackAt == null || e.NextReadBackAt <= now))
            .OrderBy(static e => e.NextReadBackAt).ThenBy(static e => e.Id)
            .Select(static e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<Booking?> GetAsync(Guid id, CancellationToken cancellationToken)
        => _context.Set<Booking>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Booking>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var wanted = ids.ToList();
        return await _context.Set<Booking>().AsNoTracking().Where(e => wanted.Contains(e.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Booking>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Lower case on both sides: typing "tick" finds "Ticket 1" (a plain Contains is case-sensitive on PostgreSQL).
        var needle = text.ToLowerInvariant();
        // The analyzers ask for a culture and for a StringComparison overload of Contains. EF Core translates neither, and the Npgsql provider does not translate ToLowerInvariant either; ToLower() becomes lower() on both sides. Test on PostgreSQL before removing this pragma.
#pragma warning disable CA1304, CA1311, CA1862
        return await _context.Set<Booking>().AsNoTracking()
            .Where(e => e.ResellerReference != null && e.ResellerReference.ToLower().Contains(needle))
            .OrderBy(static e => e.ResellerReference).ThenBy(static e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <inheritdoc />
    public async Task<BookingPage> ListAsync(int limit, BookingPosition? after, BookingFilter filter, CancellationToken cancellationToken)
    {
        // Keyset paging: stable under inserts, no offset to skip. The id breaks ties between items of the same instant.
        var items = Filtered(_context.Set<Booking>().AsNoTracking(), filter);
        if (after is not null)
        {
            var (at, id) = (after.CreatedAt, after.Id);
            items = items.Where(e => e.CreatedAt < at || (e.CreatedAt == at && e.Id.CompareTo(id) < 0));
        }

        var rows = await items.OrderByDescending(static e => e.CreatedAt).ThenByDescending(static e => e.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new BookingPage(rows.Take(limit).ToList(), rows.Count > limit);
    }

    /// <inheritdoc />
    public Task<int> CountAsync(BookingFilter filter, CancellationToken cancellationToken) => Filtered(_context.Set<Booking>(), filter).CountAsync(cancellationToken);

    // A filter keeps the rows that have, or in a reference field hold, one of its ids.
    private static IQueryable<Booking> Filtered(IQueryable<Booking> items, BookingFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Id is { } ids)
        {
            var wanted = ids.ToList();
            items = items.Where(e => wanted.Contains(e.Id));
        }

        if (filter.AvailabilitySlotId is { } availabilitySlotIds)
        {
            var wanted = availabilitySlotIds.ToList();
            items = items.Where(e => wanted.Contains(e.AvailabilitySlotId));
        }

        return items;
    }

    /// <inheritdoc />
    public void Add(Booking entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Set<Booking>().Add(entity);
    }
}
