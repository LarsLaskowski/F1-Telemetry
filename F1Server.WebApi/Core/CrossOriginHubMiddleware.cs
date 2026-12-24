using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Primitives;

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

    /// <summary>
    /// CORS policy that holds the allowed origins
    /// </summary>
    private readonly CorsPolicy _policy;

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
    /// Answers a hub request of an unlisted origin without a connection token with 403, and passes every other request on
    /// </summary>
    /// <param name="context">Context of the request</param>
    /// <returns>A task representing the asynchronous operation</returns>
    public Task InvokeAsync(HttpContext context)
    {
        var metadata = context.GetEndpoint()?.Metadata;

        // Only a page that was allowed to read the answer of the negotiation knows the token, which SignalR reads from "id"
        if (metadata?.GetMetadata<HubMetadata>() is not null
            && metadata.GetMetadata<NegotiateMetadata>() is null
            && StringValues.IsNullOrEmpty(context.Request.Query["id"])
            && CrossOriginRequest.HasUnlistedOrigin(context.Request, _policy))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;

            return Task.CompletedTask;
        }

        return _next(context);
    }

    #endregion // Methods
}