using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text.Json;

using F1Server.Data;
using F1Server.Service.Championships;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;
using F1Server.WebApi;
using F1Server.WebApi.Core;
using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Class to test the cross-origin rules of the web hosting over HTTP
/// </summary>
[TestClass]
public class WebHostingCorsTests
{
    #region Consts

    /// <summary>
    /// Origin the tests list as allowed
    /// </summary>
    private const string ListedOrigin = "https://f1.example.org";

    /// <summary>
    /// Origin that is not listed
    /// </summary>
    private const string ForeignOrigin = "https://example.org";

    /// <summary>
    /// Path of the assignment of the session 0, which the action answers with 400 before any database access
    /// </summary>
    private const string AddToChampionshipPath = "api/Championship/AddToChampionship/0";

    #endregion // Consts

    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates a web application on a free loopback port with the cross-origin rules, the controllers and the hub of the web host
    /// </summary>
    /// <param name="allowedOrigins">Origins that may call the service from another origin</param>
    /// <returns>The web application, not started yet</returns>
    private static WebApplication CreateCorsWebApplication(IReadOnlyList<string> allowedOrigins)
    {
        var builder = WebApplication.CreateBuilder();

        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));

        WebHosting.AddCrossOriginRules(builder.Services, allowedOrigins);

        builder.Services.AddSingleton<F1ServerApplicationData>();
        builder.Services.AddSingleton<LivePositionsSubscribers>();
        builder.Services.AddScoped<ChampionshipService>();
        builder.Services.AddScoped<TrackService>();
        builder.Services.AddSignalR();
        builder.Services.AddControllers().AddApplicationPart(typeof(WebHosting).Assembly);

        var webApplication = builder.Build();

        webApplication.UseRouting();

        WebHosting.UseCrossOriginRules(webApplication);

        webApplication.MapControllers();
        webApplication.MapHub<LiveSessionHub>("/live");

        return webApplication;
    }

    /// <summary>
    /// Gets the values of the <c>Access-Control-Allow-Origin</c> header
    /// </summary>
    /// <param name="response">The answer to read</param>
    /// <returns>The values, empty without the header</returns>
    private static List<string> GetAllowOriginValues(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values)
                   ? [.. values]
                   : [];
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Runs a client against a started web application
    /// </summary>
    /// <typeparam name="TResult">Type of the result of the client</typeparam>
    /// <param name="allowedOrigins">Origins the web application allows</param>
    /// <param name="runClient">Client to run, called with the address of the web application</param>
    /// <returns>The result of the client</returns>
    private async Task<TResult> RunWithWebApplicationAsync<TResult>(IReadOnlyList<string> allowedOrigins, Func<string, Task<TResult>> runClient)
    {
        var webApplication = CreateCorsWebApplication(allowedOrigins);

        await using (webApplication.ConfigureAwait(false))
        {
            await webApplication.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

            return await runClient(webApplication.Urls.First()).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sends a request to a started web application
    /// </summary>
    /// <param name="allowedOrigins">Origins the web application allows</param>
    /// <param name="method">Method of the request</param>
    /// <param name="path">Path of the request without a leading slash</param>
    /// <param name="origin">Value of the <c>Origin</c> header</param>
    /// <param name="configureRequest">Completes the request</param>
    /// <returns>The buffered answer, disposed by the caller</returns>
    private Task<HttpResponseMessage> SendAsync(IReadOnlyList<string> allowedOrigins,
                                                HttpMethod method,
                                                string path,
                                                string origin,
                                                Action<HttpRequestMessage> configureRequest)
    {
        return RunWithWebApplicationAsync(allowedOrigins, address => SendToAddressAsync($"{address}/{path}", method, origin, configureRequest));
    }

    /// <summary>
    /// Sends a request to an address
    /// </summary>
    /// <param name="address">Address of the request</param>
    /// <param name="method">Method of the request</param>
    /// <param name="origin">Value of the <c>Origin</c> header</param>
    /// <param name="configureRequest">Completes the request</param>
    /// <returns>The buffered answer, disposed by the caller</returns>
    private async Task<HttpResponseMessage> SendToAddressAsync(string address,
                                                               HttpMethod method,
                                                               string origin,
                                                               Action<HttpRequestMessage> configureRequest)
    {
        using (var handler = new HttpClientHandler
                             {
                                 UseProxy = false
                             })
        {
            using (var client = new HttpClient(handler))
            {
                using (var request = new HttpRequestMessage(method, address))
                {
                    request.Headers.Add("Origin", origin);

                    configureRequest(request);

                    return await client.SendAsync(request, TestContext.CancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>
    /// Sends a hub negotiation, a POST that may carry plain text, to a web application
    /// </summary>
    /// <param name="address">Address of the web application</param>
    /// <param name="origin">Value of the <c>Origin</c> header</param>
    /// <returns>The buffered answer, disposed by the caller</returns>
    private Task<HttpResponseMessage> NegotiateAsync(string address, string origin)
    {
        return SendToAddressAsync($"{address}/live/negotiate?negotiateVersion=1",
                                  HttpMethod.Post,
                                  origin,
                                  request => request.Content = new StringContent(string.Empty));
    }

    /// <summary>
    /// Sends a cross-origin preflight to a started web application
    /// </summary>
    /// <param name="allowedOrigins">Origins the web application allows</param>
    /// <param name="requestMethod">Method the preflight asks permission for</param>
    /// <param name="path">Path of the request without a leading slash</param>
    /// <param name="origin">Origin of the request</param>
    /// <returns>Values of the <c>Access-Control-Allow-Origin</c> header of the answer, empty without the header</returns>
    private async Task<List<string>> SendPreflightAsync(IReadOnlyList<string> allowedOrigins,
                                                        string requestMethod,
                                                        string path,
                                                        string origin)
    {
        using (var response = await SendAsync(allowedOrigins,
                                              HttpMethod.Options,
                                              path,
                                              origin,
                                              request => request.Headers.Add("Access-Control-Request-Method", requestMethod)).ConfigureAwait(false))
        {
            return GetAllowOriginValues(response);
        }
    }

    /// <summary>
    /// Sends a cross-origin preflight for the track shape route of a track and game version to a web application that allows
    /// <see cref="ListedOrigin"/>
    /// </summary>
    /// <param name="requestMethod">Method the preflight asks permission for</param>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    /// <param name="origin">Origin of the request</param>
    /// <returns>Values of the <c>Access-Control-Allow-Origin</c> header of the answer, empty without the header</returns>
    private Task<List<string>> SendTrackShapePreflightAsync(string requestMethod,
                                                            long trackDbId,
                                                            long gameVersionDbId,
                                                            string origin)
    {
        return SendPreflightAsync([ListedOrigin], requestMethod, $"api/Tracks/Track/{trackDbId}/Shape/{gameVersionDbId}", origin);
    }

    /// <summary>
    /// Opens a WebSocket to the hub of a web application that allows <see cref="ListedOrigin"/>, without a negotiation before
    /// </summary>
    /// <param name="origin">Value of the <c>Origin</c> header, <see langword="null"/> for a request without the header</param>
    /// <returns>Status code of the answer to the handshake, 101 for a connection</returns>
    private Task<HttpStatusCode> ConnectWebSocketWithoutTokenAsync(string? origin)
    {
        return RunWithWebApplicationAsync([ListedOrigin], address => ConnectWebSocketAsync(address, origin, string.Empty));
    }

    /// <summary>
    /// Negotiates with the hub of a web application that allows <see cref="ListedOrigin"/> and opens a WebSocket with the
    /// connection token of the answer
    /// </summary>
    /// <param name="origin">Value of the <c>Origin</c> header of both requests</param>
    /// <returns>Status code of the answer to the handshake, 101 for a connection</returns>
    private Task<HttpStatusCode> ConnectWebSocketWithNegotiatedTokenAsync(string origin)
    {
        return RunWithWebApplicationAsync([ListedOrigin],
                                          async address =>
                                          {
                                              using (var response = await NegotiateAsync(address, origin).ConfigureAwait(false))
                                              {
                                                  var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken).ConfigureAwait(false);

                                                  using (var negotiation = JsonDocument.Parse(body))
                                                  {
                                                      var token = negotiation.RootElement.GetProperty("connectionToken").GetString();

                                                      Assert.IsFalse(string.IsNullOrEmpty(token), "The negotiation must return a connection token to connect with!");

                                                      return await ConnectWebSocketAsync(address, origin, $"id={Uri.EscapeDataString(token)}").ConfigureAwait(false);
                                                  }
                                              }
                                          });
    }

    /// <summary>
    /// Opens a WebSocket to the hub
    /// </summary>
    /// <param name="address">Address of the web application</param>
    /// <param name="origin">Value of the <c>Origin</c> header, <see langword="null"/> for a request without the header</param>
    /// <param name="query">Query of the request, empty for none</param>
    /// <returns>Status code of the answer to the handshake, 101 for a connection</returns>
    private async Task<HttpStatusCode> ConnectWebSocketAsync(string address, string? origin, string query)
    {
        var hubAddress = new UriBuilder(address)
                         {
                             Scheme = "ws",
                             Path = "live",
                             Query = query
                         };

        using (var webSocket = new ClientWebSocket())
        {
            webSocket.Options.CollectHttpResponseDetails = true;
            webSocket.Options.Proxy = null;

            // A header set to null would be sent with an empty value
            if (origin is not null)
            {
                webSocket.Options.SetRequestHeader("Origin", origin);
            }

            // A refused handshake throws; the status code tells the results apart and stays 0 without an answer
            await webSocket.ConnectAsync(hubAddress.Uri, TestContext.CancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            return webSocket.HttpStatusCode;
        }
    }

    #endregion // Methods

    #region Test methods

    /// <summary>
    /// A preflight of a listed origin gets the permission for exactly this origin, on the controllers and on the hub
    /// </summary>
    /// <param name="requestMethod">Method the preflight asks permission for</param>
    /// <param name="path">Path of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow("GET", "api/Championship")]
    [DataRow("POST", "api/Championship/CreateChampionship")]
    [DataRow("POST", AddToChampionshipPath)]
    [DataRow("DELETE", "api/Sessions/DeleteSession/1/1")]
    [DataRow("POST", "live/negotiate")]
    public async Task WebHostingCorsPreflightListedOriginIsAllowed(string requestMethod, string path)
    {
        var allowOrigin = await SendPreflightAsync([ListedOrigin], requestMethod, path, ListedOrigin).ConfigureAwait(false);

        Assert.AreSequenceEqual([ListedOrigin], allowOrigin, $"A preflight of a listed origin for {requestMethod} {path} must allow exactly this origin!");
    }

    /// <summary>
    /// A preflight of an origin that is not listed gets no permission, on the controllers and on the hub
    /// </summary>
    /// <param name="requestMethod">Method the preflight asks permission for</param>
    /// <param name="path">Path of the request</param>
    /// <param name="origin">Origin of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow("GET", "api/Championship", ForeignOrigin)]
    [DataRow("POST", "api/Championship/CreateChampionship", ForeignOrigin)]
    [DataRow("POST", AddToChampionshipPath, ForeignOrigin)]
    [DataRow("DELETE", "api/Sessions/DeleteSession/1/1", ForeignOrigin)]
    [DataRow("DELETE", "api/Sessions/DeleteSession/1/1", "null")]
    [DataRow("POST", "live/negotiate", ForeignOrigin)]
    public async Task WebHostingCorsPreflightUnlistedOriginIsNotAllowed(string requestMethod, string path, string origin)
    {
        var allowOrigin = await SendPreflightAsync([ListedOrigin], requestMethod, path, origin).ConfigureAwait(false);

        Assert.IsEmpty(allowOrigin, $"A preflight of the unlisted origin {origin} for {requestMethod} {path} must not get Access-Control-Allow-Origin!");
    }

    /// <summary>
    /// Without a configured origin no preflight gets a permission
    /// </summary>
    /// <param name="requestMethod">Method the preflight asks permission for</param>
    /// <param name="path">Path of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow("GET", "api/Championship")]
    [DataRow("POST", AddToChampionshipPath)]
    [DataRow("DELETE", "api/Sessions/DeleteSession/1/1")]
    public async Task WebHostingCorsPreflightWithoutConfiguredOriginsAllowsNoOrigin(string requestMethod, string path)
    {
        var allowOrigin = await SendPreflightAsync([], requestMethod, path, ListedOrigin).ConfigureAwait(false);

        Assert.IsEmpty(allowOrigin, $"Without a configured origin a preflight for {requestMethod} {path} must not get Access-Control-Allow-Origin!");
    }

    /// <summary>
    /// A POST without a body of an origin that is not listed, which a browser sends without a preflight, is refused before the
    /// action runs; the action itself would answer 400
    /// </summary>
    /// <param name="origin">Origin of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(ForeignOrigin)]
    [DataRow("null")]
    public async Task WebHostingCorsBodylessPostFromUnlistedOriginIsForbidden(string origin)
    {
        using (var response = await SendAsync([ListedOrigin],
                                              HttpMethod.Post,
                                              AddToChampionshipPath,
                                              origin,
                                              _ =>
                                              {
                                              }).ConfigureAwait(false))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode, $"A POST without a body of the unlisted origin {origin} must be refused before the action runs!");
        }
    }

    /// <summary>
    /// A POST with a JSON content type of an origin that is not listed, for which a browser sends a preflight first, reaches
    /// the action, which answers 400 for the session 0
    /// </summary>
    /// <param name="contentType">Content type of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow("application/json")]
    [DataRow("application/json; charset=utf-8")]
    public async Task WebHostingCorsJsonPostFromUnlistedOriginReachesAction(string contentType)
    {
        using (var response = await SendAsync([ListedOrigin],
                                              HttpMethod.Post,
                                              AddToChampionshipPath,
                                              ForeignOrigin,
                                              request => request.Content = new StringContent("{}", MediaTypeHeaderValue.Parse(contentType))).ConfigureAwait(false))
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken).ConfigureAwait(false);

            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, $"A POST with the content type {contentType} of an unlisted origin must reach the action!");
            Assert.AreEqual("Invalid session", body, $"The answer to a POST with the content type {contentType} must come from the action!");
        }
    }

    /// <summary>
    /// The negotiation of the hub, a POST that may carry plain text, is answered for an origin that is not listed
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC4")]
    public async Task WebHostingCorsHubNegotiateFromUnlistedOriginIsAnswered()
    {
        using (var response = await RunWithWebApplicationAsync([ListedOrigin], address => NegotiateAsync(address, ForeignOrigin)).ConfigureAwait(false))
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken).ConfigureAwait(false);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, "A hub negotiation of an unlisted origin must not be refused!");
            Assert.Contains("\"connectionToken\"", body, "The answer to a hub negotiation must hold a connection token!");
        }
    }

    /// <summary>
    /// A WebSocket to the hub without a connection token, which a browser opens without a preflight, is refused for an origin
    /// that is not listed
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task WebHostingCorsWebSocketWithoutTokenFromUnlistedOriginIsForbidden()
    {
        var statusCode = await ConnectWebSocketWithoutTokenAsync(ForeignOrigin).ConfigureAwait(false);

        Assert.AreEqual(HttpStatusCode.Forbidden, statusCode, "A WebSocket without a connection token of an unlisted origin must be refused!");
    }

    /// <summary>
    /// A WebSocket with the connection token of a negotiation connects although its origin is neither listed nor the requested
    /// host, which is how the web app arrives through its proxy
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task WebHostingCorsWebSocketWithTokenFromUnlistedOriginConnects()
    {
        var statusCode = await ConnectWebSocketWithNegotiatedTokenAsync(ForeignOrigin).ConfigureAwait(false);

        Assert.AreEqual(HttpStatusCode.SwitchingProtocols, statusCode, "A WebSocket with a negotiated connection token must connect from an unlisted origin!");
    }

    /// <summary>
    /// The answer to a hub negotiation of an origin that is not listed grants no access, so a browser withholds the connection
    /// token from the page
    /// </summary>
    /// <param name="origin">Origin of the request</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(ForeignOrigin)]
    [DataRow("null")]
    public async Task WebHostingCorsHubNegotiateFromUnlistedOriginGrantsNoAccess(string origin)
    {
        using (var response = await RunWithWebApplicationAsync([ListedOrigin], address => NegotiateAsync(address, origin)).ConfigureAwait(false))
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"The hub must answer the negotiation of the unlisted origin {origin}!");
            Assert.IsEmpty(GetAllowOriginValues(response), $"The answer to a negotiation of the unlisted origin {origin} must not get Access-Control-Allow-Origin!");
        }
    }

    /// <summary>
    /// A WebSocket without a connection token connects for a client that sends no origin and for a listed origin
    /// </summary>
    /// <param name="origin">Origin of the request, <see langword="null"/> for a request without the header</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow(null)]
    [DataRow(ListedOrigin)]
    public async Task WebHostingCorsWebSocketWithoutTokenConnects(string? origin)
    {
        var statusCode = await ConnectWebSocketWithoutTokenAsync(origin).ConfigureAwait(false);

        Assert.AreEqual(HttpStatusCode.SwitchingProtocols, statusCode, $"A WebSocket without a connection token must connect with the origin '{origin ?? "none"}'!");
    }

    /// <summary>
    /// A cross-origin preflight for deleting a track shape gets no permission of any origin, so a browser never sends the
    /// deletion, and the shape stays
    /// </summary>
    /// <param name="origin">Origin of the request</param>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC7")]
    [DataRow(ForeignOrigin, 771900021, 771900022)]
    [DataRow(ListedOrigin, 771900023, 771900024)]
    public async Task WebHostingCorsPreflightForTrackShapeDeleteAllowsNoOrigin(string origin, long trackDbId, long gameVersionDbId)
    {
        TrackShapeTestData.StoreTestShape(trackDbId, gameVersionDbId);

        var allowOrigin = await SendTrackShapePreflightAsync("DELETE", trackDbId, gameVersionDbId, origin).ConfigureAwait(false);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, gameVersionDbId).ConfigureAwait(false);

        Assert.IsEmpty(allowOrigin, $"A preflight of {origin} for deleting a track shape must not get Access-Control-Allow-Origin!");
        Assert.IsNotNull(points, "The shape must stay after a cross-origin preflight for its deletion!");
    }

    #endregion // Test methods
}