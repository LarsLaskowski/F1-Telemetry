using System.Net;

using F1Server.Core.Observability;
using F1Server.Db.Entity;
using F1Server.Observability;
using F1Server.Service.Tracks;
using F1Server.Tests.Observability;
using F1Server.WebApi;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Class to test the observability and logging setup of the web hosting
/// </summary>
[TestClass]
public class WebHostingTests
{
    #region Consts

    /// <summary>
    /// Name of the control source and meter the tests add
    /// </summary>
    private const string ControlName = "F1Server.Tests.Control";

    /// <summary>
    /// Origin of the cross-origin preflight requests
    /// </summary>
    private const string ForeignOrigin = "https://example.org";

    #endregion // Consts

    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates an observability configuration with the console target and endpoints no connection is made to
    /// </summary>
    /// <returns>The configuration</returns>
    private static ObservabilityConfiguration CreateConfiguration()
    {
        var endpoint = new Uri("http://127.0.0.1:1");

        return new ObservabilityConfiguration
               {
                   OpenTelemetryTarget = TracingTarget.Console,
                   OpenTelemetryTracesEndpoint = endpoint,
                   OpenTelemetryMetricsEndpoint = endpoint,
                   OpenTelemetryLoggingEndpoint = endpoint
               };
    }

    /// <summary>
    /// Creates a configuration without a metrics endpoint, so no OTLP connection is attempted
    /// </summary>
    /// <returns>The configuration</returns>
    private static ObservabilityConfiguration CreateConfigurationWithoutMetricsEndpoint()
    {
        return new ObservabilityConfiguration
               {
                   OpenTelemetryTarget = TracingTarget.Console,
                   OpenTelemetryMetricsEndpoint = null
               };
    }

    /// <summary>
    /// Stores a complete straight test shape of a track for a game version
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    private static void StoreTestShape(long trackDbId, long gameVersionDbId)
    {
        const int trackLength = 300;

        var recorder = new TrackShapeRecorder(trackDbId, trackLength);

        foreach (var lapDistance in Enumerable.Range(0, trackLength))
        {
            recorder.Builder.AddSample(new TrackShapeSample(lapDistance, lapDistance, 0f, 0f));
        }

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, recorder, gameVersionDbId), "The test shape must be stored!");
        }
    }

    /// <summary>
    /// Creates a web application on a free loopback port with the CORS policy and the controllers of the web host
    /// </summary>
    /// <returns>The web application, not started yet</returns>
    private static WebApplication CreateCorsWebApplication()
    {
        var builder = WebApplication.CreateBuilder();

        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));

        WebHosting.AddCorsPolicy(builder.Services);

        builder.Services.AddScoped<TrackService>();
        builder.Services.AddControllers().AddApplicationPart(typeof(WebHosting).Assembly);

        var webApplication = builder.Build();

        webApplication.UseRouting();
        webApplication.UseCors(WebHosting.CorsPolicyName);
        webApplication.MapControllers();

        return webApplication;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Sends a cross-origin preflight for the track shape route of a track and game version to a started web application
    /// </summary>
    /// <param name="requestMethod">Method the preflight asks permission for</param>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    /// <returns>Values of the <c>Access-Control-Allow-Origin</c> header of the answer, empty without the header</returns>
    private async Task<List<string>> SendTrackShapePreflightAsync(string requestMethod, long trackDbId, long gameVersionDbId)
    {
        var webApplication = CreateCorsWebApplication();

        await using (webApplication.ConfigureAwait(false))
        {
            await webApplication.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

            var address = webApplication.Urls.First();

            using (var handler = new HttpClientHandler
                                 {
                                     UseProxy = false
                                 })
            {
                using (var client = new HttpClient(handler))
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Options, $"{address}/api/Tracks/Track/{trackDbId}/Shape/{gameVersionDbId}"))
                    {
                        request.Headers.Add("Origin", ForeignOrigin);
                        request.Headers.Add("Access-Control-Request-Method", requestMethod);

                        using (var response = await client.SendAsync(request, TestContext.CancellationToken).ConfigureAwait(false))
                        {
                            await webApplication.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

                            return response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values)
                                       ? [.. values]
                                       : [];
                        }
                    }
                }
            }
        }
    }

    #endregion // Methods

    #region Test methods

    /// <summary>
    /// A cross-origin preflight for deleting a track shape gets no permission of any origin, so a browser never sends the
    /// deletion, and the shape stays
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task WebHostingCorsPreflightForTrackShapeDeleteAllowsNoOrigin()
    {
        const long trackDbId = 771900021;
        const long gameVersionDbId = 771900022;

        StoreTestShape(trackDbId, gameVersionDbId);

        var allowedOrigins = await SendTrackShapePreflightAsync("DELETE", trackDbId, gameVersionDbId).ConfigureAwait(false);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, gameVersionDbId).ConfigureAwait(false);

        Assert.IsEmpty(allowedOrigins, "A cross-origin preflight for deleting a track shape must not get Access-Control-Allow-Origin!");
        Assert.IsNotNull(points, "The shape must stay after a cross-origin preflight for its deletion!");
    }

    /// <summary>
    /// A cross-origin preflight for reading a track shape gets the permission of any origin, which proves that the setup
    /// of the preflight tests applies the CORS policy of the web host
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task WebHostingCorsPreflightForTrackShapeGetAllowsAnyOrigin()
    {
        var allowedOrigins = await SendTrackShapePreflightAsync("GET", 771900023, 771900024).ConfigureAwait(false);

        Assert.AreSequenceEqual(["*"], allowedOrigins, "A cross-origin preflight for reading a track shape must allow any origin!");
    }

    /// <summary>
    /// The tracer provider of the web host records the control source but neither source of the service
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void WebHostingConfigureWebTracingServiceSourcesNotRecorded()
    {
        var processor = new RecordingActivityProcessor();
        var builder = Sdk.CreateTracerProviderBuilder();

        WebHosting.ConfigureWebTracing(builder, CreateConfiguration(), ResourceBuilder.CreateDefault());

        builder.AddSource(ControlName)
               .AddProcessor(processor);

        using (var controlSource = new System.Diagnostics.ActivitySource(ControlName))
            using (var provider = builder.Build())
            {
                AppActivity.SrvSource.StartActivity("service")?.Dispose();

                AppActivity.ApiSource.StartActivity("api")?.Dispose();

                controlSource.StartActivity("control")?.Dispose();

                provider.ForceFlush();
            }

        Assert.AreSequenceEqual([ControlName], processor.SourceNames, "Only the control source may be recorded, not F1-Telemetry or F1-Telemetry-WebAPI!");
    }

    /// <summary>
    /// The meter provider of the web host exports the control meter but not the meter of the service
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void WebHostingConfigureWebMetricsServiceMeterNotExported()
    {
        var exporter = new RecordingMetricExporter();
        var builder = Sdk.CreateMeterProviderBuilder();

        WebHosting.ConfigureWebMetrics(builder, CreateConfigurationWithoutMetricsEndpoint(), ResourceBuilder.CreateDefault());

        builder.AddMeter(ControlName)
               .AddReader(new BaseExportingMetricReader(exporter));

        using (var serviceMeter = new System.Diagnostics.Metrics.Meter(MetricsName.F1MeterName))
            using (var controlMeter = new System.Diagnostics.Metrics.Meter(ControlName))
                using (var provider = builder.Build())
                {
                    serviceMeter.CreateCounter<long>("service-counter").Add(1);
                    controlMeter.CreateCounter<long>("control-counter").Add(1);

                    provider.ForceFlush();
                }

        var meterNames = exporter.MeterNames.Distinct().ToArray();

        Assert.DoesNotContain(MetricsName.F1MeterName, meterNames, "The meter of the service must not be exported by the web host!");
        Assert.Contains(ControlName, meterNames, "The control meter must be exported by the web host!");
    }

    /// <summary>
    /// The start-up logger of a web application is enabled for errors and its factory holds the console provider
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task WebHostingCreateStartupLoggerWebApplicationLogsToConsole()
    {
        var webApplication = WebApplication.CreateBuilder().Build();

        await using (webApplication.ConfigureAwait(false))
        {
            var logger = WebHosting.CreateStartupLogger(webApplication.Services);

            var providers = webApplication.Services.GetServices<ILoggerProvider>();

            Assert.AreNotSame(NullLogger.Instance, logger, "The start-up logger must not be the null logger!");
            Assert.IsTrue(logger.IsEnabled(LogLevel.Error), "The start-up logger must be enabled for errors!");
            Assert.Contains(p => p is ConsoleLoggerProvider, providers, "The factory of the web host must hold the console provider, so start-up failures reach the console!");
        }
    }

    #endregion // Test methods
}