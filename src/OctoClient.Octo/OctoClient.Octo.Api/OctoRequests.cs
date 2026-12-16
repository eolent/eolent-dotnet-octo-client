using System;
using Microsoft.AspNetCore.Http;

namespace OctoClient.Octo.Api;

/// <summary>Helpers of the module's hand-written endpoint code.</summary>
internal static class OctoRequests
{
    /// <summary>Whether the request carries no body at all (an action whose body is optional).</summary>
    public static bool HasNoBody(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.ContentLength == 0 || (request.ContentLength is null && !request.Headers.ContainsKey("Transfer-Encoding"));
    }
}
