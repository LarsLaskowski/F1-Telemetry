using System.Diagnostics.Metrics;

using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Observability;
using F1Server.Service.Processors;
using F1Server.Service.Runtime;
using F1Server.Tests.Data;
using F1Server.Tests.Processors;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests;

/// <summary>
/// Tests of the error reporting of the packet processor
/// </summary>
[TestClass]
public class PacketProcessorLastErrorTests
{
    #region Constants

    /// <summary>
    /// Distinctive exception message that must never reach a metric tag
    /// </summary>
    private const string ErrorMarker = "marker-705 secret text";

    /// <summary>
    /// Length of truncated test packets, longer than every packet header but shorter than every expected packet size
    /// </summary>
    private const int TruncatedPacketLength = 32;

    /// <summary>
    /// Offset of the packet type inside a packet header of a game version before 2023
    /// </summary>
    private const int PacketTypeOffset = 5;

    /// <summary>
    /// Unique session identifier shared by the packets of the failing processor test
    /// </summary>
    private const ulong SessionIdentifier = 705705705705UL;

    /// <summary>
    /// Offset of the unique session identifier inside a packet header of the game version 2025
    /// </summary>
    private const int SessionIdentifierOffset = 7;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a packet processor with an isolated service provider and without database usage
    /// </summary>
    /// <returns>Packet processor instance</returns>
    private static PacketProcessor CreatePacketProcessor()
    {
        return CreatePacketProcessor(new AppMetrics());
    }

    /// <summary>
    /// Creates a packet processor with an isolated service provider, the given metrics and without database usage
    /// </summary>
    /// <param name="appMetrics">Application metrics of the packet processor</param>
    /// <returns>Packet processor instance</returns>
    private static PacketProcessor CreatePacketProcessor(AppMetrics? appMetrics)
    {
        return CreatePacketProcessor(appMetrics, false);
    }

    /// <summary>
    /// Creates a packet processor with an isolated service provider and the given metrics
    /// </summary>
    /// <param name="appMetrics">Application metrics of the packet processor, or null for none</param>
    /// <param name="useDatabase">Flag using the test database</param>
    /// <returns>Packet processor instance</returns>
    private static PacketProcessor CreatePacketProcessor(AppMetrics? appMetrics, bool useDatabase)
    {
        var applicationData = new F1ServerApplicationData
                              {
                                  AppMetrics = appMetrics,
                                  Logger = NullLogger.Instance
                              };

        var services = new ServiceCollection();

        services.AddSingleton(applicationData);
        services.AddSingleton(new PacketAnalyzer());

        return new PacketProcessor(services.BuildServiceProvider(), useDatabase);
    }

    /// <summary>
    /// Reads a sample packet file into received packet data
    /// </summary>
    /// <param name="fileName">Name of the sample packet file</param>
    /// <param name="isTruncated">Truncate the packet to a length that is too short for its payload?</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData GetPacketData(string fileName, bool isTruncated)
    {
        var packetContent = File.ReadAllBytes(Path.Combine("SampleData", fileName));

        var receivedData = new ReceivedPacketData();

        receivedData.SetRawData(isTruncated ? packetContent.AsSpan(0, TruncatedPacketLength).ToArray() : packetContent);

        Assert.IsNotNull(receivedData.PacketHeader, $"Header of {fileName} could not be parsed!");

        return receivedData;
    }

    /// <summary>
    /// Reads a sample packet file and replaces its packet type, so that a packet type can be tested
    /// for which the reported game version provides no transformation
    /// </summary>
    /// <param name="fileName">Name of the sample packet file of a game version before 2023</param>
    /// <param name="packetType">Packet type to write into the packet header</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData GetPacketDataWithPacketType(string fileName, PacketTypes packetType)
    {
        var packetContent = File.ReadAllBytes(Path.Combine("SampleData", fileName));

        packetContent[PacketTypeOffset] = (byte)(packetType - 1);

        var receivedData = new ReceivedPacketData();

        receivedData.SetRawData(packetContent);

        Assert.AreEqual(packetType, receivedData.PacketHeader?.PacketType, $"Packet type of {fileName} could not be replaced!");

        return receivedData;
    }

    /// <summary>
    /// Reads a sample packet file of the game version 2025 and replaces its unique session identifier,
    /// so that packets of different sample files belong to the same session
    /// </summary>
    /// <param name="fileName">Name of the sample packet file</param>
    /// <param name="sessionIdentifier">Unique session identifier to write into the packet header</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData GetPacketDataWithSessionIdentifier(string fileName, ulong sessionIdentifier)
    {
        var packetContent = File.ReadAllBytes(Path.Combine("SampleData", fileName));

        BitConverter.GetBytes(sessionIdentifier).CopyTo(packetContent, SessionIdentifierOffset);

        var receivedData = new ReceivedPacketData();

        receivedData.SetRawData(packetContent);

        Assert.AreEqual(sessionIdentifier, receivedData.PacketHeader?.UniqueSessionId, $"Session identifier of {fileName} could not be replaced!");

        return receivedData;
    }

    /// <summary>
    /// Creates a processor that has recorded a failure with the given exception
    /// </summary>
    /// <param name="exception">Exception to record, or null for a processor without failure</param>
    /// <returns>Testable processor</returns>
    private static TestableProcessor CreateFailedProcessor(Exception? exception)
    {
        var processor = new TestableProcessor(TestData.ServiceProvider,
                                              new PacketHeader(),
                                              new LiveGameData
                                              {
                                                  GameVersion = 2025
                                              });

        if (exception != null)
        {
            processor.InvokeSetLastException(exception);
        }

        return processor;
    }

    /// <summary>
    /// Records a processor failure and collects the measurements of the processing error counter
    /// </summary>
    /// <param name="packetProcessor">Packet processor</param>
    /// <param name="appMetrics">Application metrics the packet processor reports to</param>
    /// <param name="processor">Failed processor</param>
    /// <returns>Collected measurements with their tags</returns>
    private static List<(long Value, Dictionary<string, object?> Tags)> CollectProcessingErrors(PacketProcessor packetProcessor, AppMetrics appMetrics, BaseProcessor processor)
    {
        var measurements = new List<(long Value, Dictionary<string, object?> Tags)>();

        using (var listener = new MeterListener())
        {
            listener.InstrumentPublished = (instrument, meterListener) =>
                                           {
                                               if (ReferenceEquals(instrument, appMetrics.ProcessingErrors))
                                               {
                                                   meterListener.EnableMeasurementEvents(instrument);
                                               }
                                           };
            listener.SetMeasurementEventCallback<long>((_, value, tags, _) => measurements.Add((value, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value))));
            listener.Start();

            packetProcessor.RecordProcessorError(PacketTypes.CarTelemetry, processor);
        }

        return measurements;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// A packet that cannot be converted must report the reason of the packet analyzer
    /// </summary>
    /// <param name="fileName">Name of the sample packet file</param>
    [TestMethod]
    [DataRow("F1-2025-Session.packet")]
    [DataRow("F1-2025-CarTelemetry.packet")]
    [DataRow("F1-2025-Participants.packet")]
    public void PacketProcessorProcessPacketTruncatedPacketReportsLastError(string fileName)
    {
        using (var packetProcessor = CreatePacketProcessor())
        {
            var isProcessed = packetProcessor.ProcessPacket(GetPacketData(fileName, true));

            Assert.IsFalse(isProcessed, $"Truncated packet {fileName} must not be processed!");
            Assert.IsNotEmpty(packetProcessor.LastError, $"Truncated packet {fileName} must report an error!");
        }
    }

    /// <summary>
    /// A converted packet must not report an error, also not the error of a previously rejected packet
    /// </summary>
    [TestMethod]
    public void PacketProcessorProcessPacketAfterRejectedPacketClearsLastError()
    {
        using (var packetProcessor = CreatePacketProcessor())
        {
            packetProcessor.ProcessPacket(GetPacketData("F1-2025-Session.packet", true));

            Assert.IsNotEmpty(packetProcessor.LastError, "Truncated session packet must report an error!");

            var isProcessed = packetProcessor.ProcessPacket(GetPacketData("F1-2025-Session.packet", false));

            Assert.IsTrue(isProcessed, "Full size session packet must be processed!");
            Assert.IsEmpty(packetProcessor.LastError, "Error of the previous packet must not be reported again!");
        }
    }

    /// <summary>
    /// A packet type that is received but not converted must not report an error
    /// </summary>
    [TestMethod]
    public void PacketProcessorProcessPacketUnconvertedPacketTypeKeepsLastErrorEmpty()
    {
        using (var packetProcessor = CreatePacketProcessor())
        {
            packetProcessor.ProcessPacket(GetPacketData("F1-2023-TyreSets.packet", false));

            Assert.IsEmpty(packetProcessor.LastError, "A packet type that is not converted must not report an error!");
        }
    }

    /// <summary>
    /// A packet type that the reported game version does not support must not report an error
    /// </summary>
    [TestMethod]
    public void PacketProcessorProcessPacketUnsupportedGameVersionKeepsLastErrorEmpty()
    {
        using (var packetProcessor = CreatePacketProcessor())
        {
            // The session history packet exists since F1 2021, so the transformation of a F1 2020 packet returns no object and no reason
            var isProcessed = packetProcessor.ProcessPacket(GetPacketDataWithPacketType("F1-2020-Session.packet", PacketTypes.SessionHistory));

            Assert.IsFalse(isProcessed, "A packet without a transformation for its game version must not be processed!");
            Assert.IsEmpty(packetProcessor.LastError, "A packet type that the game version does not support must not report an error!");
        }
    }

    /// <summary>
    /// A failed processor is counted with the packet type and the exception type name, never with the exception text
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void PacketProcessorRecordProcessorErrorTagsPacketTypeAndErrorType()
    {
        var appMetrics = new AppMetrics();

        using (var packetProcessor = CreatePacketProcessor(appMetrics))
        {
            var measurements = CollectProcessingErrors(packetProcessor, appMetrics, CreateFailedProcessor(new InvalidOperationException(ErrorMarker)));

            Assert.HasCount(1, measurements, "Exactly one measurement must be recorded for a failed processor!");
            Assert.AreEqual(1L, measurements[0].Value, "The measurement must count one error!");

            var tags = measurements[0].Tags;

            Assert.AreEqual("ErrorType,PacketType", string.Join(",", tags.Keys.Order()), "The measurement must carry exactly the packet type and the error type tag!");
            Assert.AreEqual(PacketTypes.CarTelemetry, tags["PacketType"], "The packet type tag must hold the processed packet type!");
            Assert.AreEqual("InvalidOperationException", tags["ErrorType"], "The error type tag must hold the exception type name!");

            foreach (var tag in tags)
            {
                Assert.DoesNotContain(ErrorMarker, tag.Value?.ToString() ?? string.Empty, $"Tag {tag.Key} must not contain the exception message!");
                Assert.DoesNotContain("   at ", tag.Value?.ToString() ?? string.Empty, $"Tag {tag.Key} must not contain a stack trace!");
            }
        }
    }

    /// <summary>
    /// A failed processor reports its full exception text as last error
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void PacketProcessorRecordProcessorErrorKeepsFullTextInLastError()
    {
        var appMetrics = new AppMetrics();
        var processor = CreateFailedProcessor(new InvalidOperationException(ErrorMarker));

        using (var packetProcessor = CreatePacketProcessor(appMetrics))
        {
            packetProcessor.RecordProcessorError(PacketTypes.CarTelemetry, processor);

            Assert.AreEqual(processor.LastException, packetProcessor.LastError, "The last error must hold the full exception text of the processor!");
            Assert.Contains(ErrorMarker, packetProcessor.LastError, "The last error must contain the exception message!");
        }
    }

    /// <summary>
    /// A processor failure without exception text adds no measurement and keeps the last error
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void PacketProcessorRecordProcessorErrorWithoutExceptionRecordsNothing()
    {
        var appMetrics = new AppMetrics();

        using (var packetProcessor = CreatePacketProcessor(appMetrics))
        {
            packetProcessor.ProcessPacket(GetPacketData("F1-2025-Session.packet", true));

            var lastError = packetProcessor.LastError;

            Assert.IsNotEmpty(lastError, "Truncated session packet must report an error first!");

            var measurements = CollectProcessingErrors(packetProcessor, appMetrics, CreateFailedProcessor(null));

            Assert.IsEmpty(measurements, "A processor without exception text must not be counted!");
            Assert.AreEqual(lastError, packetProcessor.LastError, "A processor without exception text must keep the last error!");
        }
    }

    /// <summary>
    /// A processor that fails while processing a packet is reported by the packet processor with the last error and the error counter
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void PacketProcessorProcessPacketFailingProcessorReportsLastErrorAndCounts()
    {
        var appMetrics = new AppMetrics();
        var measurements = new List<(long Value, Dictionary<string, object?> Tags)>();

        using (var packetProcessor = CreatePacketProcessor(appMetrics, true))
            using (var listener = new MeterListener())
            {
                listener.InstrumentPublished = (instrument, meterListener) =>
                                               {
                                                   if (ReferenceEquals(instrument, appMetrics.ProcessingErrors))
                                                   {
                                                       meterListener.EnableMeasurementEvents(instrument);
                                                   }
                                               };
                listener.SetMeasurementEventCallback<long>((_, value, tags, _) => measurements.Add((value, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value))));
                listener.Start();

                packetProcessor.ProcessPacket(GetPacketDataWithSessionIdentifier("F1-2025-Session.packet", SessionIdentifier));

                var session = packetProcessor.Session;

                Assert.IsNotNull(session, "The session packet must create the session!");
                Assert.IsTrue(session.IsValid, "The created session must be valid for the car telemetry processor!");

                // A participant entry without data makes the car telemetry processor fail
                session.HasParticipants = true;

                Assert.IsTrue(session.Participants.TryAdd(0, null!), "The participant entry could not be registered!");

                packetProcessor.ProcessPacket(GetPacketDataWithSessionIdentifier("F1-2025-CarTelemetry.packet", SessionIdentifier));

                Assert.Contains("NullReferenceException", packetProcessor.LastError, "The last error must hold the exception of the processor!");
                Assert.HasCount(1, measurements, "Exactly one processing error must be counted!");
                Assert.AreEqual("NullReferenceException", measurements[0].Tags["ErrorType"], "The error type tag must hold the exception type name!");
                Assert.AreEqual(PacketTypes.CarTelemetry, measurements[0].Tags["PacketType"], "The packet type tag must hold the processed packet type!");
            }
    }

    /// <summary>
    /// Without metrics a failed processor still reports its last error
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void PacketProcessorRecordProcessorErrorWithoutMetricsKeepsLastError()
    {
        var processor = CreateFailedProcessor(new InvalidOperationException(ErrorMarker));

        using (var packetProcessor = CreatePacketProcessor(null))
        {
            packetProcessor.RecordProcessorError(PacketTypes.CarTelemetry, processor);

            Assert.AreEqual(processor.LastException, packetProcessor.LastError, "The last error must be reported without metrics!");
        }
    }

    #endregion // Methods
}