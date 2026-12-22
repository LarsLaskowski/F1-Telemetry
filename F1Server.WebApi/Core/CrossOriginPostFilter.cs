using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;

namespace F1Server.WebApi.Core;

/// <summary>
/// Filter that refuses a cross-site <c>POST</c> request a browser sends without a preflight
/// </summary>
internal sealed class CrossOriginPostFilter : IAuthorizationFilter
{
    #region Fields

#pragma warning disable S4487 // Skeleton: removed with the implementation
    /// <summary>
    /// CORS policy that holds the allowed origins
    /// </summary>
    private readonly CorsPolicy _policy;
#pragma warning restore S4487 // Skeleton: removed with the implementation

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

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <inheritdoc/>
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // IAuthorizationFilter
}