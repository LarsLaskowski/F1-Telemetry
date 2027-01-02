using System.Diagnostics;

using F1Server.Core.Observability;
using F1Server.Data;
using F1Server.Tests.Data;
using F1Server.Tests.Processors;
using F1Server.WebApi.Controllers;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.WebApi.Controllers;

/// <summary>
/// Contains unit tests verifying the server feature checks of the <see cref="ServerHealthController"/>
/// </summary>
[TestClass]
public class ServerHealthControllerTests
{
    #region Static methods

    /// <summary>
    /// Creates application data of a receiving server with a ready telemetry writer
    /// </summary>
    /// <returns>Application data</returns>
    private static F1ServerApplicationData CreateReceivingAppData()
    {
        return new F1ServerApplicationData
               {
                   IsReceiving = true,
                   TelemetryWriter = new RecordingTelemetryWriter()
               };
    }

    /// <summary>
    /// Creates a server health controller
    /// </summary>
    /// <param name="appData">Application data</param>
    /// <returns>Server health controller</returns>
    private static ServerHealthController CreateController(F1ServerApplicationData appData)
    {
        return new ServerHealthController(appData, NullLogger<ServerHealthController>.Instance);
    }

    /// <summary>
    /// Changes the application data so the given scenario makes the server unhealthy
    /// </summary>
    /// <param name="appData">Application data</param>
    /// <param name="scenario">Name of the unhealthy scenario</param>
    private static void ConfigureScenario(F1ServerApplicationData appData, string scenario)
    {
        switch (scenario)
        {
            case "NotReceiving":
                {
                    appData.IsReceiving = false;
                }
                break;

            case "NoWriter":
                {
                    appData.TelemetryWriter = null;
                }
                break;

            case "WriterNotReady":
                {
                    appData.TelemetryWriter = new RecordingTelemetryWriter
                                              {
                                                  IsReady = false
                                              };
                }
                break;

            case "MetricsNotInitialized":
                {
                    appData.IsMetricsConfigured = true;
                }
                break;

            default:
                {
                    appData.IsTracingConfigured = true;
                }
                break;
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a receiving server without configured observability features reports a healthy server
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void ServerHealthControllerGetReceivingServerReturnsOk()
    {
        var result = CreateController(CreateReceivingAppData()).Get();

        Assert.IsInstanceOfType<OkResult>(result, "A receiving server with a ready telemetry writer should report a healthy server!");
    }

    /// <summary>
    /// Verifies that a telemetry writer that is not configured does not make the server unhealthy
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ServerHealthControllerGetUnconfiguredTelemetryWriterReturnsOk()
    {
        var appData = CreateReceivingAppData();

        appData.TelemetryWriter = new RecordingTelemetryWriter
                                  {
                                      IsConfigured = false,
                                      IsReady = false
                                  };

        var result = CreateController(appData).Get();

        Assert.IsInstanceOfType<OkResult>(result, "A telemetry writer that is not configured should report a healthy server!");
    }

    /// <summary>
    /// Verifies that a configured telemetry writer that is not ready reports an unhealthy server
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void ServerHealthControllerGetConfiguredTelemetryWriterNotReadyReturnsBadRequest()
    {
        var appData = CreateReceivingAppData();

        appData.TelemetryWriter = new RecordingTelemetryWriter
                                  {
                                      IsConfigured = true,
                                      IsReady = false
                                  };

        var result = CreateController(appData).Get();

        Assert.IsInstanceOfType<BadRequestResult>(result, "A configured telemetry writer that is not ready should report an unhealthy server!");
    }

    /// <summary>
    /// Verifies that a server that is not receiving data reports an unhealthy server
    /// </summary>
    [TestMethod]
    public void ServerHealthControllerGetNotReceivingServerReturnsBadRequest()
    {
        var appData = CreateReceivingAppData();

        appData.IsReceiving = false;

        var result = CreateController(appData).Get();

        Assert.IsInstanceOfType<BadRequestResult>(result, "A server that is not receiving data should report an unhealthy server!");
    }

    /// <summary>
    /// Verifies that a missing telemetry writer reports an unhealthy server
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void ServerHealthControllerGetWithoutTelemetryWriterReturnsBadRequest()
    {
        var appData = CreateReceivingAppData();

        appData.TelemetryWriter = null;

        var result = CreateController(appData).Get();

        Assert.IsInstanceOfType<BadRequestResult>(result, "A missing telemetry writer should report an unhealthy server!");
    }

    /// <summary>
    /// Verifies that configured but uninitialized metrics report an unhealthy server
    /// </summary>
    [TestMethod]
    public void ServerHealthControllerGetConfiguredMetricsWithoutInstanceReturnsBadRequest()
    {
        var appData = CreateReceivingAppData();

        appData.IsMetricsConfigured = true;

        var result = CreateController(appData).Get();

        Assert.IsInstanceOfType<BadRequestResult>(result, "Configured but uninitialized metrics should report an unhealthy server!");
    }

    /// <summary>
    /// Verifies that configured logging reports a healthy server only with a logger factory
    /// </summary>
    /// <param name="hasLoggerFactory">Is a logger factory available?</param>
    /// <param name="expectedHealthy">Expected health state</param>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void ServerHealthControllerGetConfiguredLoggingRequiresLoggerFactory(bool hasLoggerFactory, bool expectedHealthy)
    {
        var appData = CreateReceivingAppData();

        appData.IsLoggingConfigured = true;
        appData.LoggerFactory = hasLoggerFactory ? NullLoggerFactory.Instance : null;

        var result = CreateController(appData).Get();

        Assert.AreEqual(expectedHealthy, result is OkResult, "The health state with configured logging is not as expected!");
    }

    /// <summary>
    /// Verifies that configured tracing with an attached listener reports a healthy server and creates no activity source
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ServerHealthControllerGetConfiguredTracingWithListenerReturnsOk()
    {
        var appData = CreateReceivingAppData();
        var knownSources = new HashSet<ActivitySource>();

        appData.IsTracingConfigured = true;

        using var listener = new ActivityListener
                             {
                                 ShouldListenTo = knownSources.Add,
                                 Sample = (ref options) => ActivitySamplingResult.AllData
                             };

        ActivitySource.AddActivityListener(listener);

        var result = CreateController(appData).Get();

        Assert.IsInstanceOfType<OkResult>(result, "Configured tracing with an attached listener should report a healthy server!");
        Assert.IsEmpty(knownSources.Where(source => source.Name == AppActivity.SrvSource.Name && source != AppActivity.SrvSource), "The health check should not create an activity source of its own!");
    }

    /// <summary>
    /// Verifies that each unhealthy state writes its own log record
    /// </summary>
    /// <param name="scenario">Name of the unhealthy scenario</param>
    /// <param name="expectedEvent">Name of the expected log event</param>
    [TestMethod]
    [DataRow("NotReceiving", "ServerNotReceiving")]
    [DataRow("NoWriter", "TelemetryWriterNotAvailable")]
    [DataRow("WriterNotReady", "TelemetryWriterNotReady")]
    [DataRow("MetricsNotInitialized", "MetricsNotInitialized")]
    [DataRow("NoListeners", "NoActivitySourceListeners")]
    public void ServerHealthControllerGetUnhealthyStateWritesLogRecord(string scenario, string expectedEvent)
    {
        var appData = CreateReceivingAppData();
        var logger = new TypedRecordingLogger<ServerHealthController>();

        ConfigureScenario(appData, scenario);

        var result = new ServerHealthController(appData, logger).Get();

        Assert.IsInstanceOfType<BadRequestResult>(result, "An unhealthy state should report an unhealthy server!");
        Assert.Contains(expectedEvent, logger.EventNames, "The unhealthy state should be logged!");
    }

    /// <summary>
    /// Verifies that the health check works without a logger
    /// </summary>
    /// <param name="scenario">Name of the unhealthy scenario</param>
    [TestMethod]
    [DataRow("NotReceiving")]
    [DataRow("NoWriter")]
    [DataRow("WriterNotReady")]
    [DataRow("MetricsNotInitialized")]
    [DataRow("NoListeners")]
    public void ServerHealthControllerGetWithoutLoggerReturnsBadRequest(string scenario)
    {
        var appData = CreateReceivingAppData();

        ConfigureScenario(appData, scenario);

        var result = new ServerHealthController(appData, null!).Get();

        Assert.IsInstanceOfType<BadRequestResult>(result, "An unhealthy state without a logger should report an unhealthy server!");
    }

    /// <summary>
    /// Verifies that a missing logger factory with configured logging is logged
    /// </summary>
    [TestMethod]
    public void ServerHealthControllerGetConfiguredLoggingWithoutLoggerFactoryWritesLogRecord()
    {
        var appData = CreateReceivingAppData();
        var logger = new TypedRecordingLogger<ServerHealthController>();

        appData.IsLoggingConfigured = true;

        var result = new ServerHealthController(appData, logger).Get();

        Assert.IsInstanceOfType<BadRequestResult>(result, "Configured logging without a logger factory should report an unhealthy server!");
        Assert.Contains("NoLoggerFactory", logger.EventNames, "The missing logger factory should be logged!");
    }

    /// <summary>
    /// Verifies that a configured telemetry writer that is ready reports a healthy server
    /// </summary>
    [TestMethod]
    public void ServerHealthControllerGetConfiguredReadyTelemetryWriterReturnsOk()
    {
        var appData = CreateReceivingAppData();

        appData.TelemetryWriter = new RecordingTelemetryWriter
                                  {
                                      IsConfigured = true,
                                      IsReady = true
                                  };

        var result = CreateController(appData).Get();

        Assert.IsInstanceOfType<OkResult>(result, "A configured and ready telemetry writer should report a healthy server!");
    }

    #endregion // Methods
}