using F1Server.WebApi.Core;
using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Class to test the middleware that refuses hub requests of unlisted origins without a connection token
/// </summary>
[TestClass]
public class CrossOriginHubMiddlewareTests
{
    #region Consts

    /// <summary>
    /// Origin the policy of the tests allows
    /// </summary>
    private const string ListedOrigin = "https://f1.example.org";

    /// <summary>
    /// Origin that is not listed
    /// </summary>
    private const string ForeignOrigin = "https://example.org";

    #endregion // Consts

    #region Static methods

    /// <summary>
    /// Runs the middleware, with a policy that allows <see cref="ListedOrigin"/>, for a request
    /// </summary>
    /// <param name="endpoint">Endpoint the routing selected, <see langword="null"/> for none</param>
    /// <param name="origin">Value of the <c>Origin</c> header</param>
    /// <param name="query">Query string of the request with its leading question mark, empty for none</param>
    /// <returns>The status code of the answer and whether the request reached the next delegate</returns>
    private static async Task<(int StatusCode, bool IsNextCalled)> RunMiddlewareAsync(Endpoint? endpoint, string origin, string query)
    {
        var isNextCalled = false;
        var policy = new CorsPolicyBuilder(ListedOrigin).Build();
        var httpContext = new DefaultHttpContext();

        httpContext.Request.Headers.Origin = origin;
        httpContext.Request.QueryString = new QueryString(query);
        httpContext.SetEndpoint(endpoint);

        var middleware = new CrossOriginHubMiddleware(_ =>
                                                      {
                                                          isNextCalled = true;

                                                          return Task.CompletedTask;
                                                      },
                                                      policy);

        await middleware.InvokeAsync(httpContext).ConfigureAwait(false);

        return (httpContext.Response.StatusCode, isNextCalled);
    }

    /// <summary>
    /// Creates an endpoint with metadata
    /// </summary>
    /// <param name="metadata">Metadata of the endpoint</param>
    /// <returns>The endpoint</returns>
    private static Endpoint CreateEndpoint(params object[] metadata)
    {
        return new Endpoint(null, new EndpointMetadataCollection(metadata), "Test endpoint");
    }

    /// <summary>
    /// Gets the endpoints the rule does not cover
    /// </summary>
    /// <returns>Description and endpoint of each case</returns>
    private static IEnumerable<(string Description, Endpoint? Endpoint)> GetOtherEndpoints()
    {
        yield return ("hub negotiation", CreateEndpoint(new HubMetadata(typeof(LiveSessionHub)), new NegotiateMetadata()));
        yield return ("endpoint without hub metadata", CreateEndpoint());
        yield return ("no endpoint", null);
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// A hub request of an origin that is not listed is refused with 403 before the hub sees it when the connection token is
    /// missing or empty
    /// </summary>
    /// <param name="origin">Origin of the request</param>
    /// <param name="query">Query string of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(ForeignOrigin, "")]
    [DataRow(ForeignOrigin, "?id=")]
    [DataRow(ForeignOrigin, "?id")]
    [DataRow(ForeignOrigin, "?other=1")]
    [DataRow("null", "")]
    [DataRow("null", "?id=")]
    [DataRow("null", "?id")]
    [DataRow("null", "?other=1")]
    [DataRow("http://f1.example.org", "")]
    [DataRow("https://f1.example.org:8443", "")]
    public async Task CrossOriginHubMiddlewareUnlistedOriginWithoutTokenIsForbidden(string origin, string query)
    {
        var endpoint = CreateEndpoint(new HubMetadata(typeof(LiveSessionHub)));

        var (statusCode, isNextCalled) = await RunMiddlewareAsync(endpoint, origin, query).ConfigureAwait(false);

        Assert.AreEqual(StatusCodes.Status403Forbidden, statusCode, $"A hub request of the unlisted origin '{origin}' with the query '{query}' must be answered with 403!");
        Assert.IsFalse(isNextCalled, $"A hub request of the unlisted origin '{origin}' with the query '{query}' must not reach the hub!");
    }

    /// <summary>
    /// A request of an unlisted origin without a connection token reaches the next delegate when it is the negotiation of the
    /// hub, goes to another endpoint or to none
    /// </summary>
    /// <param name="description">Description of the endpoint</param>
    /// <param name="endpoint">Endpoint of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC5")]
    [DynamicData(nameof(GetOtherEndpoints))]
    public async Task CrossOriginHubMiddlewareOtherEndpointIsNotRefused(string description, Endpoint? endpoint)
    {
        var (statusCode, isNextCalled) = await RunMiddlewareAsync(endpoint, ForeignOrigin, string.Empty).ConfigureAwait(false);

        Assert.AreEqual(StatusCodes.Status200OK, statusCode, $"The rule must not change the answer of a request to: {description}!");
        Assert.IsTrue(isNextCalled, $"The rule must pass on a request to: {description}!");
    }

    #endregion // Test methods
}