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

/// <summary>The availability mirror through the application's context: the tenant filter of the data layer decides what exists.</summary>
public sealed class EfAvailabilityMirrorStore(EolentDbContext context) : IAvailabilityMirrorStore
{
    /// <inheritdoc />
    public async Task<AvailabilityTarget?> GetTargetAsync(Guid optionId, CancellationToken cancellationToken)
    {
        var option = await context.Set<ProductOption>().AsNoTracking().SingleOrDefaultAsync(o => o.Id == optionId, cancellationToken).ConfigureAwait(false);
        if (option is null)
        {
            return null;
        }

        var product = await context.Set<Product>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == option.ProductId, cancellationToken).ConfigureAwait(false);
        return product is null ? null : new AvailabilityTarget(option.Id, option.SupplierId, product.SupplierId, product.TimeZone);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListOptionIdsAsync(CancellationToken cancellationToken)
        => await context.Set<ProductOption>().AsNoTracking().OrderBy(static o => o.Id).Select(static o => o.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AvailabilitySlot>> LoadWindowAsync(Guid optionId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken)
        => await context.Set<AvailabilitySlot>().Where(s => s.ProductOptionId == optionId && s.LocalDate >= firstDate && s.LocalDate <= lastDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(AvailabilitySlot entity) => context.Set<AvailabilitySlot>().Add(entity ?? throw new ArgumentNullException(nameof(entity)));

    /// <inheritdoc />
    public void Remove(AvailabilitySlot entity) => context.Set<AvailabilitySlot>().Remove(entity ?? throw new ArgumentNullException(nameof(entity)));
}
