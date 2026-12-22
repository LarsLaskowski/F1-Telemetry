using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace F1Server.WebApi.Core;

/// <summary>
/// Filter that refuses a cross-site <c>POST</c> request a browser sends without a preflight
/// </summary>
internal sealed class CrossOriginPostFilter : IAuthorizationFilter
{
    #region Fields

    /// <summary>
    /// CORS policy that holds the allowed origins
    /// </summary>
    private readonly CorsPolicy _policy;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="policy">CORS policy that holds the allowed origins</param>
    public CrossOriginPostFilter(CorsPolicy policy)
    {
        _policy = policy;
    }

    #endregion // Constructors

    #region IAuthorizationFilter

    /// <inheritdoc/>
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        var origin = request.Headers.Origin;

        // A browser sends a POST without a preflight unless it has a JSON content type; a preflight covers every other method that changes data
        if (HttpMethods.IsPost(request.Method)
            && origin.Count > 0
            && _policy.IsOriginAllowed(origin.ToString()) == false
            && request.HasJsonContentType() == false)
        {
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        }
    }

    #endregion // IAuthorizationFilter
}