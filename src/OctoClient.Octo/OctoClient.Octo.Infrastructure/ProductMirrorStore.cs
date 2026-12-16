using System;
using System.Threading;
using System.Threading.Tasks;
using Eolent.Kernel.Data;
using Microsoft.EntityFrameworkCore;
using OctoClient.Octo.Application;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Infrastructure;

/// <summary>The product mirror through the application's context: the tenant filter of the data layer decides what exists.</summary>
public sealed class EfProductMirrorStore(EolentDbContext context) : IProductMirrorStore
{
    /// <inheritdoc />
    public async Task<ProductMirror> LoadAsync(CancellationToken cancellationToken)
    {
        var products = await context.Set<Product>().ToListAsync(cancellationToken).ConfigureAwait(false);
        var options = await context.Set<ProductOption>().ToListAsync(cancellationToken).ConfigureAwait(false);
        var units = await context.Set<ProductUnit>().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ProductMirror(products, options, units);
    }

    /// <inheritdoc />
    public void Add(Product entity) => context.Set<Product>().Add(entity ?? throw new ArgumentNullException(nameof(entity)));

    /// <inheritdoc />
    public void Add(ProductOption entity) => context.Set<ProductOption>().Add(entity ?? throw new ArgumentNullException(nameof(entity)));

    /// <inheritdoc />
    public void Add(ProductUnit entity) => context.Set<ProductUnit>().Add(entity ?? throw new ArgumentNullException(nameof(entity)));

    /// <inheritdoc />
    public void Remove(Product entity) => context.Set<Product>().Remove(entity ?? throw new ArgumentNullException(nameof(entity)));

    /// <inheritdoc />
    public void Remove(ProductOption entity) => context.Set<ProductOption>().Remove(entity ?? throw new ArgumentNullException(nameof(entity)));

    /// <inheritdoc />
    public void Remove(ProductUnit entity) => context.Set<ProductUnit>().Remove(entity ?? throw new ArgumentNullException(nameof(entity)));
}
