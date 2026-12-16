using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>The rows of the product mirror (products, options and units of the current tenant), tracked, so the sync can compare them with the supplier's list and change them in one commit.</summary>
/// <param name="Products">Every product.</param>
/// <param name="Options">Every option.</param>
/// <param name="Units">Every unit.</param>
public sealed record ProductMirror(IReadOnlyList<Product> Products, IReadOnlyList<ProductOption> Options, IReadOnlyList<ProductUnit> Units);

/// <summary>The persistence of the product sync. The Infrastructure layer implements it.</summary>
public interface IProductMirrorStore
{
    /// <summary>Loads the whole mirror of the current tenant, tracked.</summary>
    Task<ProductMirror> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Starts tracking a new product.</summary>
    void Add(Product entity);

    /// <summary>Starts tracking a new option.</summary>
    void Add(ProductOption entity);

    /// <summary>Starts tracking a new unit.</summary>
    void Add(ProductUnit entity);

    /// <summary>Marks a product for removal.</summary>
    void Remove(Product entity);

    /// <summary>Marks an option for removal.</summary>
    void Remove(ProductOption entity);

    /// <summary>Marks a unit for removal.</summary>
    void Remove(ProductUnit entity);

    /// <summary>Marks every availability slot of these options for removal (the options are being removed).</summary>
    Task RemoveSlotsAsync(IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken);
}
