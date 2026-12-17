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

/// <summary>The table of the ProductUnit. The application's migrations create it from the combined model (modules ship no migrations).</summary>
public sealed class ProductUnitModel : IModuleModel
{
    /// <inheritdoc />
    public void Configure(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<ProductUnit>(entity =>
        {
            entity.ToTable("octo_productunits");
            entity.HasKey(static e => e.Id);
            entity.Property(static e => e.Id).ValueGeneratedNever();
            entity.Property(static e => e.Name).HasMaxLength(CreateProductUnitValidator.NameLength).IsRequired();
            entity.Property(static e => e.SupplierId).HasMaxLength(CreateProductUnitValidator.SupplierIdLength).IsRequired();
            entity.Property(static e => e.ProductOptionId);
            entity.Property(static e => e.Type).HasMaxLength(CreateProductUnitValidator.TypeLength);
            entity.HasIndex(static e => new { e.TenantId, e.Name });
            entity.HasIndex(static e => new { e.TenantId, e.CreatedAt });

            entity.HasIndex(static e => new { e.TenantId, e.ProductOptionId, e.SupplierId }).IsUnique();
        });
    }
}

/// <summary>Reads and adds rows through the application's context: the tenant filter of the data layer decides what exists.</summary>
public sealed class EfProductUnitStore : IProductUnitStore
{
    private readonly EolentDbContext _context;

    /// <summary>Creates the store; it lives as long as the request.</summary>
    public EfProductUnitStore(EolentDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <inheritdoc />
    public Task<ProductUnit?> GetAsync(Guid id, CancellationToken cancellationToken)
        => _context.Set<ProductUnit>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductUnit>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var wanted = ids.ToList();
        return await _context.Set<ProductUnit>().AsNoTracking().Where(e => wanted.Contains(e.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductUnit>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Lower case on both sides: typing "tick" finds "Ticket 1" (a plain Contains is case-sensitive on PostgreSQL).
        var needle = text.ToLowerInvariant();
        // The analyzers ask for a culture and for a StringComparison overload of Contains. EF Core translates neither, and the Npgsql provider does not translate ToLowerInvariant either; ToLower() becomes lower() on both sides. Test on PostgreSQL before removing this pragma.
#pragma warning disable CA1304, CA1311, CA1862
        return await _context.Set<ProductUnit>().AsNoTracking()
            .Where(e => e.Name.ToLower().Contains(needle))
            .OrderBy(static e => e.Name).ThenBy(static e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <inheritdoc />
    public async Task<ProductUnitPage> ListAsync(int limit, ProductUnitPosition? after, ProductUnitFilter filter, CancellationToken cancellationToken)
    {
        // Keyset paging: stable under inserts, no offset to skip. The id breaks ties between items of the same instant.
        var items = Filtered(_context.Set<ProductUnit>().AsNoTracking(), filter);
        if (after is not null)
        {
            var (at, id) = (after.CreatedAt, after.Id);
            items = items.Where(e => e.CreatedAt < at || (e.CreatedAt == at && e.Id.CompareTo(id) < 0));
        }

        var rows = await items.OrderByDescending(static e => e.CreatedAt).ThenByDescending(static e => e.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ProductUnitPage(rows.Take(limit).ToList(), rows.Count > limit);
    }

    /// <inheritdoc />
    public Task<int> CountAsync(ProductUnitFilter filter, CancellationToken cancellationToken) => Filtered(_context.Set<ProductUnit>(), filter).CountAsync(cancellationToken);

    // A filter keeps the rows that have, or in a reference field hold, one of its ids.
    private static IQueryable<ProductUnit> Filtered(IQueryable<ProductUnit> items, ProductUnitFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Id is { } ids)
        {
            var wanted = ids.ToList();
            items = items.Where(e => wanted.Contains(e.Id));
        }

        if (filter.ProductOptionId is { } productOptionIds)
        {
            var wanted = productOptionIds.ToList();
            items = items.Where(e => wanted.Contains(e.ProductOptionId));
        }

        return items;
    }

    /// <inheritdoc />
    public void Add(ProductUnit entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Set<ProductUnit>().Add(entity);
    }

    /// <inheritdoc />
    public Task<ProductUnit?> FindByKeyAsync(Guid productOptionId, string supplierId, CancellationToken cancellationToken)
        => _context.Set<ProductUnit>().SingleOrDefaultAsync(e => e.ProductOptionId == productOptionId && e.SupplierId == supplierId, cancellationToken);

    /// <inheritdoc />
    public Task RemoveAsync(ProductUnit entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Set<ProductUnit>().Remove(entity);
        return Task.CompletedTask;
    }
}
