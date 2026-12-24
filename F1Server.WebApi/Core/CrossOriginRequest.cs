using Microsoft.AspNetCore.Cors.Infrastructure;

namespace F1Server.WebApi.Core;

/// <summary>
/// Origin test of a request against the cross-origin rules
/// </summary>
internal static class CrossOriginRequest
{
    #region Static methods

    /// <summary>
    /// Determines whether the request carries an <c>Origin</c> that the policy does not allow
    /// </summary>
    /// <param name="request">Request to test</param>
    /// <param name="policy">CORS policy that holds the allowed origins</param>
    /// <returns><see langword="true"/> if the request has an origin that is not allowed</returns>
    internal static bool HasUnlistedOrigin(HttpRequest request, CorsPolicy policy)
    {
        var origin = request.Headers.Origin;

        return origin.Count > 0
               && policy.IsOriginAllowed(origin.ToString()) == false;
    }

    #endregion // Static methods
}