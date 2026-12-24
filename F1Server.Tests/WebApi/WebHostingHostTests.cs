using System.Net;
using System.Text;

using F1Server.Data;
using F1Server.Service.Championships;
using F1Server.WebApi;
using F1Server.WebApi.Core;
using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Class to test the check of the requested host over HTTP, from the value of the variable to the answer
/// </summary>
[TestClass]
public class WebHostingHostTests
{
    #region Consts

    /// <summary>
    /// Host name the tests list as accepted
    /// </summary>
    private const string ListedHost = "f1.example.org";

    /// <summary>
    /// Host name that is neither listed nor a local name
    /// </summary>
    private const string ForeignHost = "evil.example";

    /// <summary>
    /// Path of the assignment of the session 0, which the action answers with 400 before any database access
    /// </summary>
    private const string ControllerPath = "api/Championship/AddToChampionship/0";

    /// <summary>
    /// Text that only the action of <see cref="ControllerPath"/> writes; the host check answers 400 as well
    /// </summary>
    private const string ControllerAnswer = "Invalid session";

    /// <summary>
    /// Path of the hub negotiation
    /// </summary>
    private const string HubPath = "live/negotiate?negotiateVersion=1";

    /// <summary>
    /// Text that only the hub writes in the answer to a negotiation
    /// </summary>
    private const string HubAnswer = "\"connectionToken\"";

    #endregion // Consts

    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates a web application on a free loopback port with the request rules, the controllers and the hub of the web host
    /// </summary>
    /// <param name="allowedHosts">Value of the variable holding the accepted host names, <see langword="null"/> when it is not set</param>
    /// <returns>The web application, not started yet</returns>
    private static WebApplication CreateHostWebApplication(string? allowedHosts)
    {
        var builder = WebApplication.CreateBuilder();

        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));

        using (var settingsProvider = CreateSettingsProvider(allowedHosts))
        {
            WebHosting.AddRequestRules(builder, settingsProvider);
        }

        builder.Services.AddSingleton<F1ServerApplicationData>();
        builder.Services.AddSingleton<LivePositionsSubscribers>();
        builder.Services.AddScoped<ChampionshipService>();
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
    /// Creates the services that provide the settings, read from stub variables
    /// </summary>
    /// <param name="allowedHosts">Value of the variable holding the accepted host names, <see langword="null"/> when it is not set</param>
    /// <returns>The services, disposed by the caller</returns>
    private static ServiceProvider CreateSettingsProvider(string? allowedHosts)
    {
        var services = new ServiceCollection();

        services.AddSingleton(CrossOriginSettings.Read(_ => null, TextWriter.Null));
        services.AddSingleton(AllowedHostSettings.Read(name => name == "F1SERVER_ALLOWED_HOSTS" ? allowedHosts : null, TextWriter.Null));

        return services.BuildServiceProvider();
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Sends a POST with a JSON content type to a started web application
    /// </summary>
    /// <param name="allowedHosts">Value of the variable holding the accepted host names, <see langword="null"/> when it is not set</param>
    /// <param name="path">Path of the request without a leading slash</param>
    /// <param name="host">Value of the <c>Host</c> header</param>
    /// <param name="forwardedHost">Value of the <c>X-Forwarded-Host</c> header, <see langword="null"/> for a request without the header</param>
    /// <returns>Status code and body of the answer</returns>
    private async Task<(HttpStatusCode StatusCode, string Body)> PostAsync(string? allowedHosts,
                                                                           string path,
                                                                           string host,
                                                                           string? forwardedHost = null)
    {
        var webApplication = CreateHostWebApplication(allowedHosts);

        await using (webApplication.ConfigureAwait(false))
        {
            await webApplication.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

            using (var request = new HttpRequestMessage(HttpMethod.Post, $"{webApplication.Urls.First()}/{path}"))
            {
                request.Headers.Host = host;
                request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

                if (forwardedHost is not null)
                {
                    request.Headers.Add("X-Forwarded-Host", forwardedHost);
                }

                return await SendAsync(request).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Sends a request without a proxy
    /// </summary>
    /// <param name="request">Request to send</param>
    /// <returns>Status code and body of the answer</returns>
    private async Task<(HttpStatusCode StatusCode, string Body)> SendAsync(HttpRequestMessage request)
    {
        using (var handler = new HttpClientHandler
                             {
                                 UseProxy = false
                             })
        {
            using (var client = new HttpClient(handler))
            {
                using (var response = await client.SendAsync(request, TestContext.CancellationToken).ConfigureAwait(false))
                {
                    var body = await response.Content.ReadAsStringAsync(TestContext.CancellationToken).ConfigureAwait(false);

                    return (response.StatusCode, body);
                }
            }
        }
    }

    #endregion // Methods

    #region Test methods

    /// <summary>
    /// A request for a host that is neither listed nor a local name is refused before the action or the hub runs
    /// </summary>
    /// <param name="host">Value of the <c>Host</c> header</param>
    /// <param name="path">Path of the request</param>
    /// <param name="endpointAnswer">Text only the endpoint itself writes</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(ForeignHost, ControllerPath, ControllerAnswer)]
    [DataRow("evil.example:8080", ControllerPath, ControllerAnswer)]
    [DataRow("sub.f1.example.org", ControllerPath, ControllerAnswer)]
    [DataRow("f1.example.org.evil.example", ControllerPath, ControllerAnswer)]
    [DataRow("192.168.1.10", ControllerPath, ControllerAnswer)]
    [DataRow(ForeignHost, HubPath, HubAnswer)]
    [DataRow("evil.example:8080", HubPath, HubAnswer)]
    [DataRow("sub.f1.example.org", HubPath, HubAnswer)]
    [DataRow("f1.example.org.evil.example", HubPath, HubAnswer)]
    [DataRow("192.168.1.10", HubPath, HubAnswer)]
    public async Task WebHostingHostUnlistedHostIsRefused(string host, string path, string endpointAnswer)
    {
        var (statusCode, body) = await PostAsync(ListedHost, path, host).ConfigureAwait(false);

        Assert.AreEqual(HttpStatusCode.BadRequest, statusCode, $"A POST to {path} for the unlisted host {host} must be refused!");
        Assert.DoesNotContain(endpointAnswer, body, $"A POST for the unlisted host {host} must be refused before {path} runs!");
    }

    /// <summary>
    /// A listed name in <c>X-Forwarded-Host</c>, which any client can send, does not make a foreign host accepted
    /// </summary>
    /// <param name="path">Path of the request</param>
    /// <param name="endpointAnswer">Text only the endpoint itself writes</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(ControllerPath, ControllerAnswer)]
    [DataRow(HubPath, HubAnswer)]
    public async Task WebHostingHostForwardedHostDoesNotReplaceHost(string path, string endpointAnswer)
    {
        var (statusCode, body) = await PostAsync(ListedHost, path, ForeignHost, ListedHost).ConfigureAwait(false);

        Assert.AreEqual(HttpStatusCode.BadRequest, statusCode, $"A listed name in X-Forwarded-Host must not make the foreign host accepted for {path}!");
        Assert.DoesNotContain(endpointAnswer, body, $"A POST with a listed name in X-Forwarded-Host only must be refused before {path} runs!");
    }

    /// <summary>
    /// A request for a listed host or a local name reaches the action and the hub, whatever its port and letter case
    /// </summary>
    /// <param name="host">Value of the <c>Host</c> header</param>
    /// <param name="path">Path of the request</param>
    /// <param name="endpointAnswer">Text only the endpoint itself writes</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow(ListedHost, ControllerPath, ControllerAnswer)]
    [DataRow("F1.Example.ORG:8080", ControllerPath, ControllerAnswer)]
    [DataRow("localhost", ControllerPath, ControllerAnswer)]
    [DataRow("LOCALHOST:4810", ControllerPath, ControllerAnswer)]
    [DataRow("127.0.0.1", ControllerPath, ControllerAnswer)]
    [DataRow("127.0.0.1:4810", ControllerPath, ControllerAnswer)]
    [DataRow("[::1]", ControllerPath, ControllerAnswer)]
    [DataRow("[::1]:4810", ControllerPath, ControllerAnswer)]
    [DataRow(ListedHost, HubPath, HubAnswer)]
    [DataRow("localhost:4810", HubPath, HubAnswer)]
    public async Task WebHostingHostAcceptedHostIsAnswered(string host, string path, string endpointAnswer)
    {
        var (_, body) = await PostAsync(ListedHost, path, host).ConfigureAwait(false);

        Assert.Contains(endpointAnswer, body, $"A POST for the accepted host {host} must reach {path}!");
    }

    /// <summary>
    /// Without any entry in the variable a request for any host reaches the action and the hub
    /// </summary>
    /// <param name="allowedHosts">Value of the variable</param>
    /// <param name="host">Value of the <c>Host</c> header</param>
    /// <param name="path">Path of the request</param>
    /// <param name="endpointAnswer">Text only the endpoint itself writes</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(null, ForeignHost, ControllerPath, ControllerAnswer)]
    [DataRow(null, "192.168.1.10:8080", ControllerPath, ControllerAnswer)]
    [DataRow(null, ForeignHost, HubPath, HubAnswer)]
    [DataRow("", ForeignHost, ControllerPath, ControllerAnswer)]
    [DataRow(" , ,", ForeignHost, ControllerPath, ControllerAnswer)]
    public async Task WebHostingHostWithoutListEveryHostIsAnswered(string? allowedHosts,
                                                                   string host,
                                                                   string path,
                                                                   string endpointAnswer)
    {
        var (_, body) = await PostAsync(allowedHosts, path, host).ConfigureAwait(false);

        Assert.Contains(endpointAnswer, body, $"With the value '{allowedHosts}' a POST for the host {host} must reach {path}!");
    }

    /// <summary>
    /// A list with only invalid entries, also those that would switch the host filter off, refuses a foreign host
    /// </summary>
    /// <param name="allowedHosts">Value of the variable</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC5")]
    [DataRow("*")]
    [DataRow("0.0.0.0,[::]")]
    [DataRow("https://f1.example.org")]
    public async Task WebHostingHostOnlyInvalidEntriesRefuseForeignHost(string allowedHosts)
    {
        var (statusCode, body) = await PostAsync(allowedHosts, ControllerPath, ForeignHost).ConfigureAwait(false);

        Assert.AreEqual(HttpStatusCode.BadRequest, statusCode, $"The list '{allowedHosts}' without a valid entry must refuse a foreign host!");
        Assert.DoesNotContain(ControllerAnswer, body, $"The list '{allowedHosts}' without a valid entry must refuse a foreign host before the action runs!");
    }

    #endregion // Test methods
}