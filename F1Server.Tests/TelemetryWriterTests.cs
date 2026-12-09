using System.Reflection;
using System.Threading.Channels;

using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Service.Runtime;
using F1Server.Telemetry;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests;

/// <summary>
/// Class to test the telemetry writer class
/// </summary>
[TestClass]
public class TelemetryWriterTests
{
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

    #endregion // Test methods
}