using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Channels;

using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Service.Runtime;
using F1Server.Telemetry;
using F1Server.Tests.Data;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests;

/// <summary>
/// Class to test the telemetry writer class
/// </summary>
[TestClass]
public class TelemetryWriterTests
{
    #region Properties

    /// <summary>
    /// Gets or sets the test context of the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates a telemetry writer with the given configuration
    /// </summary>
    /// <param name="configuration">Telemetry configuration</param>
    /// <returns>Telemetry writer</returns>
    private static TelemetryWriter CreateWriter(TelemetryConfiguration configuration)
    {
        var services = new ServiceCollection();

        services.AddSingleton(configuration);

        using (var serviceProvider = services.BuildServiceProvider())
        {
            return new TelemetryWriter(serviceProvider);
        }
    }

    /// <summary>
    /// Creates an unconfigured writer, which has no background tasks, that takes its time from the given provider
    /// </summary>
    /// <param name="timeProvider">Time provider the writer resolves</param>
    /// <returns>Telemetry writer</returns>
    private static TelemetryWriter CreateWriter(TimeProvider timeProvider)
    {
        var services = new ServiceCollection();

        services.AddSingleton(new TelemetryConfiguration());
        services.AddSingleton(timeProvider);

        using (var serviceProvider = services.BuildServiceProvider())
        {
            return new TelemetryWriter(serviceProvider);
        }
    }

    /// <summary>
    /// Creates an unconfigured writer, which has no background reader, and marks it as ready
    /// </summary>
    /// <returns>Ready telemetry writer</returns>
    private static TelemetryWriter CreateReadyWriter()
    {
        var writer = CreateWriter(new TelemetryConfiguration());

        typeof(TelemetryWriter).GetProperty(nameof(TelemetryWriter.IsReady))!.SetValue(writer, true);

        return writer;
    }

    /// <summary>
    /// Reads all lines the writer queued for InfluxDB
    /// </summary>
    /// <param name="writer">Telemetry writer</param>
    /// <returns>Queued lines</returns>
    private static List<string> ReadQueuedLines(TelemetryWriter writer)
    {
        var channel = (Channel<string>)typeof(TelemetryWriter).GetField("_writeChannel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(writer)!;
        var lines = new List<string>();

        while (channel.Reader.TryRead(out var line))
        {
            lines.Add(line);
        }

        return lines;
    }

    /// <summary>
    /// Creates a readiness check that returns the given results in order and counts its calls
    /// </summary>
    /// <param name="calls">Receives the number of calls</param>
    /// <param name="results">Results in order, a null entry throws; the last entry repeats</param>
    /// <returns>The readiness check</returns>
    private static Func<Task<bool>> CreateCheck(int[] calls, params bool?[] results)
    {
        return () =>
               {
                   var result = results[Math.Min(calls[0], results.Length - 1)];

                   calls[0]++;

                   return result is null ? throw new InvalidOperationException("InfluxDB not reachable") : Task.FromResult(result.Value);
               };
    }

    /// <summary>
    /// Creates runtime data of a race session with the given session id
    /// </summary>
    /// <returns>Session runtime data</returns>
    private static SessionRuntimeData CreateSessionRuntimeData()
    {
        return new SessionRuntimeData(2025, 42, SessionType.Race);
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// A writer created without a configuration is not configured
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TelemetryWriterIsConfiguredWithoutConfigurationReturnsFalse()
    {
        using (var writer = CreateWriter(new TelemetryConfiguration()))
        {
            Assert.IsFalse(writer.IsConfigured, "A writer without configuration should not be configured!");
            Assert.IsFalse(writer.IsReady, "A writer without configuration should not be ready!");
        }
    }

    /// <summary>
    /// A writer created with a complete configuration is configured
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TelemetryWriterIsConfiguredWithCompleteConfigurationReturnsTrue()
    {
        var configuration = new TelemetryConfiguration();

        configuration.SetConfigurationData("http://127.0.0.1:1", "bucket", "organization", "token");

        using (var writer = CreateWriter(configuration))
        {
            Assert.IsTrue(writer.IsConfigured, "A writer with a complete configuration should be configured!");
        }
    }

    /// <summary>
    /// A ready writer queues a session data line in the invariant format
    /// </summary>
    [TestMethod]
    public void TelemetryWriterWriteSessionDataReadyQueuesLine()
    {
        using (var writer = CreateReadyWriter())
        {
            writer.WriteSessionData(CreateSessionRuntimeData(), new LiveDriverData());

            var lines = ReadQueuedLines(writer);

            Assert.HasCount(1, lines, "One line should be queued!");
            Assert.StartsWith("SessionData,session=42,type=Race ", lines[0], "The line should start with the session tags!");
        }
    }

    /// <summary>
    /// A ready writer queues a lap data line in the invariant format
    /// </summary>
    [TestMethod]
    public void TelemetryWriterWriteLapDataReadyQueuesLine()
    {
        using (var writer = CreateReadyWriter())
        {
            var lapInfo = new LapData2019
                          {
                              CurrentLapNumber = 3,
                              LapDistance = -1
                          };

            writer.WriteLapData(new IndependentLapData(), lapInfo, CreateSessionRuntimeData());

            var lines = ReadQueuedLines(writer);

            Assert.HasCount(1, lines, "One line should be queued!");
            Assert.StartsWith("LapData,lapNumber=3,session=42,type=Race ", lines[0], "The line should start with the lap tags!");
            Assert.Contains("lapDistance=0.00", lines[0], "A negative lap distance should be written as zero!");
        }
    }

    /// <summary>
    /// A ready writer queues a car telemetry line in the invariant format
    /// </summary>
    [TestMethod]
    public void TelemetryWriterWriteCarTelemetryReadyQueuesLine()
    {
        using (var writer = CreateReadyWriter())
        {
            var carTelemetry = new CarTelemetryData2019
                               {
                                   Speed = 250,
                                   BrakesTemperature = new Temperature(),
                                   TyresInnerTemperature = new Temperature(),
                                   TyresSurfaceTemperature = new Temperature(),
                                   TyresPressure = new TyresPressure()
                               };

            writer.WriteCarTelemetry(carTelemetry, CreateSessionRuntimeData(), 4);

            var lines = ReadQueuedLines(writer);

            Assert.HasCount(1, lines, "One line should be queued!");
            Assert.StartsWith("CarTelemetry,lapNumber=4,session=42,type=Race ", lines[0], "The line should start with the telemetry tags!");
            Assert.Contains("speed=250", lines[0], "The speed should be written!");
        }
    }

    /// <summary>
    /// A ready writer queues a car status line in the invariant format
    /// </summary>
    [TestMethod]
    public void TelemetryWriterWriteCarStatusReadyQueuesLine()
    {
        using (var writer = CreateReadyWriter())
        {
            var carStatus = new CarStatusData2019
                            {
                                FuelInTank = 12.5f
                            };

            writer.WriteCarStatus(carStatus, CreateSessionRuntimeData(), 5);

            var lines = ReadQueuedLines(writer);

            Assert.HasCount(1, lines, "One line should be queued!");
            Assert.StartsWith("CarStatus,lapNumber=5,session=42,type=Race ", lines[0], "The line should start with the status tags!");
            Assert.Contains("fuelLevel=12.50", lines[0], "The fuel level should be written with two decimals!");
        }
    }

    /// <summary>
    /// A writer that is not ready queues nothing
    /// </summary>
    [TestMethod]
    public void TelemetryWriterWriteNotReadyQueuesNothing()
    {
        using (var writer = CreateWriter(new TelemetryConfiguration()))
        {
            writer.WriteSessionData(CreateSessionRuntimeData(), new LiveDriverData());
            writer.WriteCarStatus(new CarStatusData2019(), CreateSessionRuntimeData(), 1);

            Assert.IsEmpty(ReadQueuedLines(writer), "A writer that is not ready should queue nothing!");
        }
    }

    /// <summary>
    /// A check returning false is repeated after the retry interval until it returns true
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TelemetryWriterWaitForReadinessNotReadyRetriesAfterInterval()
    {
        var timeProvider = new ImmediateTimeProvider();
        var calls = new int[1];

        using (var writer = CreateWriter(timeProvider))
        {
            await writer.WaitForReadinessAsync(CreateCheck(calls, false, false, true), CancellationToken.None).ConfigureAwait(false);

            Assert.AreEqual(TimeSpan.FromSeconds(10), TelemetryWriter.ReadinessRetryInterval, "The retry interval must be 10 seconds!");
            Assert.AreEqual(3, calls[0], "The check must be repeated until it returns true!");
            Assert.AreSequenceEqual([TelemetryWriter.ReadinessRetryInterval, TelemetryWriter.ReadinessRetryInterval], timeProvider.RequestedDelays, "One interval must be requested from the time provider before each repeat!");
            Assert.IsTrue(writer.IsReady, "The writer must be ready after the first true!");
        }
    }

    /// <summary>
    /// A check that throws is repeated after the retry interval
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TelemetryWriterWaitForReadinessCheckThrowsRetries()
    {
        var timeProvider = new ImmediateTimeProvider();
        var calls = new int[1];

        using (var writer = CreateWriter(timeProvider))
        {
            await writer.WaitForReadinessAsync(CreateCheck(calls, null, true), CancellationToken.None).ConfigureAwait(false);

            Assert.AreEqual(2, calls[0], "A throwing check must be repeated!");
            Assert.HasCount(1, timeProvider.RequestedDelays, "One interval must be requested after the failure!");
            Assert.IsTrue(writer.IsReady, "The writer must be ready after the repeat returned true!");
        }
    }

    /// <summary>
    /// A check returning true at once sets IsReady and is not repeated
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TelemetryWriterWaitForReadinessReadyStopsChecking()
    {
        var timeProvider = new ImmediateTimeProvider();
        var calls = new int[1];

        using (var writer = CreateWriter(timeProvider))
        {
            await writer.WaitForReadinessAsync(CreateCheck(calls, true), CancellationToken.None).ConfigureAwait(false);

            Assert.AreEqual(1, calls[0], "A ready InfluxDB must be checked once only!");
            Assert.IsEmpty(timeProvider.RequestedDelays, "No interval may be requested once ready!");
            Assert.IsTrue(writer.IsReady, "The writer must be ready!");
        }
    }

    /// <summary>
    /// Cancelling the token ends the wait without IsReady and without an exception
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TelemetryWriterWaitForReadinessCancelledStopsWithoutReady()
    {
        var timeProvider = new ImmediateTimeProvider();
        var calls = new int[1];

        using (var writer = CreateWriter(timeProvider))
            using (var cts = new CancellationTokenSource())
            {
                var innerCheck = CreateCheck(calls, false);

                await writer.WaitForReadinessAsync(() =>
                                                   {
                                                       cts.Cancel();

                                                       return innerCheck();
                                                   },
                                                   cts.Token)
                            .ConfigureAwait(false);

                Assert.AreEqual(1, calls[0], "No check may follow the cancellation!");
                Assert.IsFalse(writer.IsReady, "A cancelled wait must not set IsReady!");
            }
    }

    /// <summary>
    /// A configured writer becomes ready once InfluxDB answers its ready endpoint with status ready
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TelemetryWriterConfiguredInfluxAnswersReadyBecomesReady()
    {
        int port;

        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }

        var host = $"http://127.0.0.1:{port}/";
        var configuration = new TelemetryConfiguration();

        configuration.SetConfigurationData(host, "bucket", "org", "token");

        using (var listener = new HttpListener())
        {
            listener.Prefixes.Add(host);
            listener.Start();

            var cancellationToken = TestContext.CancellationToken;
            var serving = Task.Run(async () =>
                                   {
                                       var context = await listener.GetContextAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                                       var body = System.Text.Encoding.UTF8.GetBytes("{\"status\":\"ready\"}");

                                       context.Response.ContentType = "application/json";
                                       context.Response.ContentLength64 = body.Length;
                                       await context.Response.OutputStream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
                                       context.Response.Close();
                                   },
                                   cancellationToken);

            using (var writer = CreateWriter(configuration))
            {
                var deadline = DateTime.UtcNow.AddSeconds(8);

                while (writer.IsReady == false && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(20, TestContext.CancellationToken).ConfigureAwait(false);
                }

                Assert.IsTrue(writer.IsReady, "The writer must be ready after InfluxDB answered with status ready!");
            }

            listener.Stop();
            await serving.WaitAsync(TimeSpan.FromSeconds(2), TestContext.CancellationToken).ConfigureAwait(false);
        }
    }

    #endregion // Test methods
}