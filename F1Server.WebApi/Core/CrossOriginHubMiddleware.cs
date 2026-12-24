using Microsoft.AspNetCore.Cors.Infrastructure;

namespace F1Server.WebApi.Core;

/// <summary>
/// Middleware that refuses a hub request of an unlisted origin without a connection token
/// </summary>
internal sealed class CrossOriginHubMiddleware
{
    #region Fields

    /// <summary>
    /// Next delegate of the request pipeline
    /// </summary>
    private readonly RequestDelegate _next;

    // Skeleton: removed with the implementation
#pragma warning disable S4487
    /// <summary>
    /// CORS policy that holds the allowed origins
    /// </summary>
    private readonly CorsPolicy _policy;
#pragma warning restore S4487

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="next">Next delegate of the request pipeline</param>
    /// <param name="policy">CORS policy that holds the allowed origins</param>
    public CrossOriginHubMiddleware(RequestDelegate next, CorsPolicy policy)
    {
        _next = next;
        _policy = policy;
    }

    #endregion // Constructors

    #region Methods

    /// <summary>
    /// Handles a request
    /// </summary>
    /// <param name="context">Context of the request</param>
    /// <returns>A task representing the asynchronous operation</returns>
    public Task InvokeAsync(HttpContext context)
    {
        return _next(context);
    }

    #endregion // Methods
}