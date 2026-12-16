using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OctoClient.Octo.Domain;

namespace OctoClient.Octo.Application;

/// <summary>The position after which the next page starts: the last item of the previous page.</summary>
/// <param name="CreatedAt">When the last item was created.</param>
/// <param name="Id">Its identifier, which breaks ties between items of the same instant.</param>
public sealed record ProductPosition(DateTimeOffset CreatedAt, Guid Id);

/// <summary>The filters of a list: the ids one of which the row must have (<c>filter[id]</c>) or, for a reference field, hold (<c>filter[ticketId]</c>); null is no filter.</summary>
/// <param name="Id">The ids one of which the row has (the names of many rows are read at once this way), or null.</param>
public sealed record ProductFilter(IReadOnlyCollection<Guid>? Id = null);

/// <summary>A page of a list, newest first.</summary>
/// <param name="Items">The items of the page, at most the limit.</param>
/// <param name="HasMore">Whether more items follow the last one.</param>
public sealed record ProductPage(IReadOnlyList<Product> Items, bool HasMore);

/// <summary>The persistence the use cases need. The Infrastructure layer implements it; the application layer knows nothing of the database.</summary>
public interface IProductStore
{
    /// <summary>One tracked Product of the current tenant, or null.</summary>
    Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The rows with these ids.</summary>
    Task<IReadOnlyList<Product>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The rows whose Name contains the text (the case does not matter), at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<Product>> SearchAsync(string text, int limit, CancellationToken cancellationToken);

    /// <summary>A page of the current tenant's rows that pass the filter, newest first, after <paramref name="after"/> when given.</summary>
    Task<ProductPage> ListAsync(int limit, ProductPosition? after, ProductFilter filter, CancellationToken cancellationToken);

    /// <summary>How many rows of the current tenant pass the filter: the total of a list that was asked for it.</summary>
    Task<int> CountAsync(ProductFilter filter, CancellationToken cancellationToken);

    /// <summary>Starts tracking a new row; the unit of work saves it.</summary>
    void Add(Product entity);
}
