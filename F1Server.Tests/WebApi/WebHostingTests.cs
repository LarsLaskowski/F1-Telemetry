using F1Server.Core.Observability;
using F1Server.Observability;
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

    #endregion // Static methods

    #region Test methods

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