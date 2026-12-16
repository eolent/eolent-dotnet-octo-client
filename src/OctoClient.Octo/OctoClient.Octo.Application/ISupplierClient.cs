using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OctoClient.Octo.Application;

/// <summary>
/// The OCTO supplier as the module uses it (docs/integrations.md). The implementation is in the Infrastructure layer; it returns the module's own types, never the wire format, and reports every failure
/// as a <see cref="SupplierCallException" />. The base address, the key, the capabilities and the test mode come from the module's settings, read for each request.
/// </summary>
public interface ISupplierClient
{
    /// <summary>Every product of the supplier: all the pages of <c>GET /products</c>, following <c>Octo-Next-Page</c> until it is absent.</summary>
    Task<IReadOnlyList<SupplierProduct>> GetProductsAsync(CancellationToken cancellationToken);
}
