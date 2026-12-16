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

/// <summary>The table of the ProductOption. The application's migrations create it from the combined model (modules ship no migrations).</summary>
public sealed class ProductOptionModel : IModuleModel
{
    /// <inheritdoc />
    public void Configure(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<ProductOption>(entity =>
        {
            entity.ToTable("octo_productoptions");
            entity.HasKey(static e => e.Id);
            entity.Property(static e => e.Id).ValueGeneratedNever();
            entity.Property(static e => e.Name).HasMaxLength(CreateProductOptionValidator.NameLength).IsRequired();
            entity.Property(static e => e.SupplierId).HasMaxLength(CreateProductOptionValidator.SupplierIdLength).IsRequired();
            entity.Property(static e => e.ProductId);
            entity.Property(static e => e.IsDefault);
            entity.HasIndex(static e => new { e.TenantId, e.Name });
            entity.HasIndex(static e => new { e.TenantId, e.CreatedAt });

            entity.HasIndex(static e => new { e.TenantId, e.ProductId, e.SupplierId }).IsUnique();
        });
    }
}

/// <summary>Reads and adds rows through the application's context: the tenant filter of the data layer decides what exists.</summary>
public sealed class EfProductOptionStore : IProductOptionStore
{
    private readonly EolentDbContext _context;

    /// <summary>Creates the store; it lives as long as the request.</summary>
    public EfProductOptionStore(EolentDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <inheritdoc />
    public Task<ProductOption?> GetAsync(Guid id, CancellationToken cancellationToken)
        => _context.Set<ProductOption>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductOption>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var wanted = ids.ToList();
        return await _context.Set<ProductOption>().AsNoTracking().Where(e => wanted.Contains(e.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductOption>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Lower case on both sides: typing "tick" finds "Ticket 1" (a plain Contains is case-sensitive on PostgreSQL).
        var needle = text.ToLowerInvariant();
        // The analyzers ask for a culture and for a StringComparison overload of Contains. EF Core translates neither, and the Npgsql provider does not translate ToLowerInvariant either; ToLower() becomes lower() on both sides. Test on PostgreSQL before removing this pragma.
#pragma warning disable CA1304, CA1311, CA1862
        return await _context.Set<ProductOption>().AsNoTracking()
            .Where(e => e.Name.ToLower().Contains(needle))
            .OrderBy(static e => e.Name).ThenBy(static e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore CA1304, CA1311, CA1862
    }

    /// <inheritdoc />
    public async Task<ProductOptionPage> ListAsync(int limit, ProductOptionPosition? after, ProductOptionFilter filter, CancellationToken cancellationToken)
    {
        // Keyset paging: stable under inserts, no offset to skip. The id breaks ties between items of the same instant.
        var items = Filtered(_context.Set<ProductOption>().AsNoTracking(), filter);
        if (after is not null)
        {
            var (at, id) = (after.CreatedAt, after.Id);
            items = items.Where(e => e.CreatedAt < at || (e.CreatedAt == at && e.Id.CompareTo(id) < 0));
        }

        var rows = await items.OrderByDescending(static e => e.CreatedAt).ThenByDescending(static e => e.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ProductOptionPage(rows.Take(limit).ToList(), rows.Count > limit);
    }

    /// <inheritdoc />
    public Task<int> CountAsync(ProductOptionFilter filter, CancellationToken cancellationToken) => Filtered(_context.Set<ProductOption>(), filter).CountAsync(cancellationToken);

    // A filter keeps the rows that have, or in a reference field hold, one of its ids.
    private static IQueryable<ProductOption> Filtered(IQueryable<ProductOption> items, ProductOptionFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Id is { } ids)
        {
            var wanted = ids.ToList();
            items = items.Where(e => wanted.Contains(e.Id));
        }

        if (filter.ProductId is { } productIds)
        {
            var wanted = productIds.ToList();
            items = items.Where(e => wanted.Contains(e.ProductId));
        }

        return items;
    }

    /// <inheritdoc />
    public void Add(ProductOption entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Set<ProductOption>().Add(entity);
    }

    /// <inheritdoc />
    public Task<ProductOption?> FindByKeyAsync(Guid productId, string supplierId, CancellationToken cancellationToken)
        => _context.Set<ProductOption>().SingleOrDefaultAsync(e => e.ProductId == productId && e.SupplierId == supplierId, cancellationToken);

    /// <inheritdoc />
    public Task RemoveAsync(ProductOption entity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Set<ProductOption>().Remove(entity);
        return Task.CompletedTask;
    }
}
