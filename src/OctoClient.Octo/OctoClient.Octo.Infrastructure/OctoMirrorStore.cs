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

/// <summary>The bulk reads and writes of the mirror, through the application's context: the tenant filter of the data layer decides what exists.</summary>
public sealed class EfOctoMirrorStore : IOctoMirrorStore
{
    private readonly EolentDbContext _context;

    /// <summary>Creates the store; it lives as long as the request.</summary>
    public EfOctoMirrorStore(EolentDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Product>> ProductsAsync(CancellationToken cancellationToken)
        => await _context.Set<Product>().ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductOption>> OptionsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        var wanted = productIds.ToList();
        return await _context.Set<ProductOption>().Where(e => wanted.Contains(e.ProductId)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductUnit>> UnitsAsync(IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(optionIds);
        var wanted = optionIds.ToList();
        return await _context.Set<ProductUnit>().Where(e => wanted.Contains(e.ProductOptionId)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AvailabilitySlot>> SlotsAsync(Guid optionId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
        => await _context.Set<AvailabilitySlot>().Where(e => e.ProductOptionId == optionId && e.LocalDate >= first && e.LocalDate <= last).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> OptionIdsAsync(CancellationToken cancellationToken)
        => await _context.Set<ProductOption>().AsNoTracking().OrderBy(static e => e.CreatedAt).Select(static e => e.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> BookingsDueForReadBackAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => await _context.Set<Booking>().AsNoTracking()
            .Where(e => e.Status == BookingStatus.Unknown && e.NextReadBackAt != null && e.NextReadBackAt <= now)
            .OrderBy(static e => e.NextReadBackAt)
            .Select(static e => e.Id)
            .Take(100)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<BookingUnitItem>> UnitItemsAsync(Guid bookingId, CancellationToken cancellationToken)
        => await _context.Set<BookingUnitItem>().AsNoTracking().Where(e => e.BookingId == bookingId).OrderBy(static e => e.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(object entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Add(entity);
    }

    /// <inheritdoc />
    public void Remove(object entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        _context.Remove(entity);
    }
}
