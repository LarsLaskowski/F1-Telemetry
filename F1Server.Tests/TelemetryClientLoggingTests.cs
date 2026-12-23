using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Data;
using F1Server.Service;
using F1Server.Telemetry;
using F1Server.Tests.Data;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace F1Server.Tests;

/// <summary>
/// Tests of the log records and the packet logging of <see cref="TelemetryClient"/>
/// </summary>
[TestClass]
public class TelemetryClientLoggingTests
{
    #region Constants

    /// <summary>
    /// UDP port the busy port test occupies before the client starts receiving
    /// </summary>
    private const int BusyTestPort = 47321;

    /// <summary>
    /// UDP port used by the UDP receive test, the TCP replay port is the next port number
    /// </summary>
    private const int UdpTestPort = 47323;

    /// <summary>
    /// UDP port used by the test of a packet without header, the TCP replay port is the next port number
    /// </summary>
    private const int HeaderlessTestPort = 47325;

    /// <summary>
    /// Packet type id outside the known packet types
    /// </summary>
    private const PacketTypes UnknownPacketType = (PacketTypes)200;

    /// <summary>
    /// Game version written into the crafted packet headers
    /// </summary>
    private const ushort GameVersion = 2025;

    /// <summary>
    /// Session id written into the crafted packet headers
    /// </summary>
    private const ulong SessionId = 722722;

    /// <summary>
    /// Number of packets that keeps the logging worker behind the session changes of the summary tests
    /// </summary>
    private const int BacklogPacketCount = 200;

    #endregion // Constants

    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates a service provider with the services a <see cref="TelemetryClient"/> needs
    /// </summary>
    /// <param name="applicationData">Application data registered in the provider</param>
    /// <returns>Service provider</returns>
    private static ServiceProvider CreateServiceProvider(F1ServerApplicationData applicationData)
    {
        var services = new ServiceCollection();

        services.AddSingleton(applicationData);
        services.AddSingleton(new PacketAnalyzer());
        services.AddSingleton(new TelemetryConfiguration());

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Creates application data whose logger is a <see cref="RecordingLogger"/>, or no logger at all
    /// </summary>
    /// <param name="withLogger">Whether the application data gets a logger</param>
    /// <param name="logger">The recording logger, or null without logger</param>
    /// <returns>Application data</returns>
    private static F1ServerApplicationData CreateApplicationData(bool withLogger, out RecordingLogger? logger)
    {
        logger = withLogger ? new RecordingLogger() : null;

        return new F1ServerApplicationData
               {
                   Logger = logger!
               };
    }

    /// <summary>
    /// Creates a packet consisting of a 2023+ packet header only
    /// </summary>
    /// <param name="packetType">Packet type written into the header</param>
    /// <param name="sessionId">Session id written into the header</param>
    /// <returns>Packet bytes</returns>
    private static byte[] CreatePacket(PacketTypes packetType, ulong sessionId)
    {
        return CreatePacket(GameVersion, packetType, sessionId);
    }

    /// <summary>
    /// Creates a packet consisting of a 2023+ packet header only
    /// </summary>
    /// <param name="gameVersion">Game version written into the header</param>
    /// <param name="packetType">Packet type written into the header</param>
    /// <param name="sessionId">Session id written into the header</param>
    /// <returns>Packet bytes</returns>
    private static byte[] CreatePacket(ushort gameVersion, PacketTypes packetType, ulong sessionId)
    {
        var packet = new byte[ConstData.F12023HeaderSize];

        BinaryPrimitives.WriteUInt16LittleEndian(packet, gameVersion);

        // The header stores the packet id, which is the packet type minus one
        packet[6] = (byte)((int)packetType - 1);

        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(7), sessionId);

        return packet;
    }

    /// <summary>
    /// Reads a file that may still be written to, or returns an empty text if it does not exist yet
    /// </summary>
    /// <param name="path">Path of the file</param>
    /// <returns>Text of the file</returns>
    private static string ReadText(string path)
    {
        if (File.Exists(path) == false)
        {
            return string.Empty;
        }

        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd();
            }
        }
    }

    /// <summary>
    /// Counts the packet lines of a protocol file that may still be written to
    /// </summary>
    /// <param name="path">Path of the protocol file</param>
    /// <returns>Number of lines holding a packet number</returns>
    private static int CountPacketLines(string path)
    {
        return ReadText(path).Split('\n').Count(line => line.Contains("# Number:", StringComparison.Ordinal));
    }

    /// <summary>
    /// Asserts that a protocol file holds exactly one session start line, before every packet line
    /// </summary>
    /// <param name="path">Path of the protocol file</param>
    /// <param name="packetCount">Expected number of packet lines</param>
    private static void AssertOneSessionStartBeforePackets(string path, int packetCount)
    {
        var lines = ReadText(path).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        var startIndexes = lines.Select((line, index) => (line, index))
                                .Where(entry => entry.line.Contains("# Session starts", StringComparison.Ordinal))
                                .Select(entry => entry.index)
                                .ToArray();

        var firstPacketIndex = Array.FindIndex(lines, line => line.Contains("# Number:", StringComparison.Ordinal));

        Assert.HasCount(1, startIndexes, $"The protocol {path} must hold exactly one session start line!");
        Assert.AreEqual(packetCount, lines.Count(line => line.Contains("# Number:", StringComparison.Ordinal)), $"The protocol {path} must hold one line per packet!");
        Assert.IsLessThan(firstPacketIndex, startIndexes[0], $"The session start line of {path} must precede the packet lines!");
    }

    /// <summary>
    /// Waits until a condition holds or ten seconds have passed
    /// </summary>
    /// <param name="condition">Condition to wait for</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>A task representing the asynchronous operation</returns>
    private static async Task WaitForAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        var timeout = DateTime.UtcNow.AddSeconds(10);

        while (condition() == false && DateTime.UtcNow < timeout)
        {
            await Task.Delay(25, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Creates a received packet from raw bytes
    /// </summary>
    /// <param name="rawData">Raw packet bytes</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData CreateReceivedPacket(byte[] rawData)
    {
        var packetData = new ReceivedPacketData();

        packetData.SetRawData(rawData);

        return packetData;
    }

    /// <summary>
    /// Counts the files below a directory, or returns 0 if it does not exist yet
    /// </summary>
    /// <param name="path">Path of the directory</param>
    /// <returns>Number of files</returns>
    private static int CountFiles(string path)
    {
        return Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories).Length : 0;
    }

    /// <summary>
    /// Deletes a temporary directory of a test if it exists
    /// </summary>
    /// <param name="path">Path of the directory</param>
    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
    }

    /// <summary>
    /// Creates a client that logs packets and protocols below a directory
    /// </summary>
    /// <param name="serviceProvider">Services of the client</param>
    /// <param name="rootPath">Directory receiving the packet files and one protocol file per session</param>
    /// <returns>Telemetry client</returns>
    private static TelemetryClient CreateLoggingClient(IServiceProvider serviceProvider, string rootPath)
    {
        return new TelemetryClient(serviceProvider, false, false)
               {
                   UsePacketLogging = true,
                   PacketLoggingPath = Path.Combine(rootPath, "packets", "#session"),
                   PacketLoggingProtocolName = Path.Combine(rootPath, "protocol-#session.log")
               };
    }

    /// <summary>
    /// Gets the protocol file a client of <see cref="CreateLoggingClient"/> writes for a session
    /// </summary>
    /// <param name="rootPath">Logging directory of the client</param>
    /// <param name="sessionId">Session id</param>
    /// <returns>Path of the protocol file</returns>
    private static string GetProtocolPath(string rootPath, ulong sessionId)
    {
        return Path.Combine(rootPath, $"protocol-{sessionId}.log");
    }

    /// <summary>
    /// Enqueues lap data packets of one session
    /// </summary>
    /// <param name="telemetryClient">Client receiving the packets</param>
    /// <param name="sessionId">Session id of the packets</param>
    /// <param name="packetCount">Number of packets</param>
    private static void EnqueuePackets(TelemetryClient telemetryClient, ulong sessionId, int packetCount)
    {
        for (var packetIndex = 0; packetIndex < packetCount; packetIndex++)
        {
            var packet = CreatePacket(PacketTypes.LapData, sessionId);

            telemetryClient.EnqueueReplayPacket(packet, packet.Length);
        }
    }

    /// <summary>
    /// Records processed packets in the metrics of the current session
    /// </summary>
    /// <param name="statistics">Statistics of the client</param>
    /// <param name="packetCount">Number of packets</param>
    private static void RecordProcessedPackets(TelemetryStatistics statistics, int packetCount)
    {
        for (var packetIndex = 0; packetIndex < packetCount; packetIndex++)
        {
            statistics.CurrentSessionMetrics.UpdatePacketStatistics(PacketTypes.LapData, 0);
        }
    }

    /// <summary>
    /// Changes through a chain of sessions without waiting, beginning with <see cref="SessionId"/>. The first session
    /// records one packet, every following one a packet more than its predecessor, and each of them is finished
    /// </summary>
    /// <param name="statistics">Statistics of the client</param>
    /// <param name="finishedSessionCount">Number of sessions that are finished</param>
    private static void ChangeThroughSessions(TelemetryStatistics statistics, int finishedSessionCount)
    {
        statistics.CheckChangeSession(SessionId, GameVersion);

        for (var sessionIndex = 0; sessionIndex < finishedSessionCount; sessionIndex++)
        {
            RecordProcessedPackets(statistics, sessionIndex + 1);

            statistics.CheckChangeSession(SessionId + (ulong)sessionIndex + 1, GameVersion);
        }
    }

    /// <summary>
    /// Reads the total packet number of the session summary in a protocol file
    /// </summary>
    /// <param name="path">Path of the protocol file</param>
    /// <returns>Total as written, or an empty text without summary</returns>
    private static string ReadSummaryTotal(string path)
    {
        return ReadText(path).Split('\n')
                             .Where(line => line.StartsWith("Total packets received", StringComparison.Ordinal))
                             .Select(line => line[(line.IndexOf(':') + 1)..].Trim())
                             .FirstOrDefault() ?? string.Empty;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that a client asked for web hosting without a registered implementation logs the missing
    /// implementation, and that a client without logger is created all the same
    /// </summary>
    /// <param name="withLogger">Whether the application data has a logger</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TelemetryClientWebHostingNotRegisteredLogsWarning(bool withLogger)
    {
        var applicationData = CreateApplicationData(withLogger, out var logger);

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, false, true))
            {
                Assert.AreEqual(withLogger, telemetryClient.Logger is not null, "The client must use the logger of the application data!");

                if (logger is not null)
                {
                    Assert.Contains(nameof(TelemetryClientLog.WebHostingNotRegistered), logger.EventNames, "The missing web hosting implementation must be logged!");
                }
            }
        }
    }

    /// <summary>
    /// Test to verify that starting to receive on a port in use fails, keeps the socket error and logs it
    /// </summary>
    /// <param name="withLogger">Whether the application data has a logger</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TelemetryClientStartReceivingPortInUseReturnsFalse(bool withLogger)
    {
        var applicationData = CreateApplicationData(withLogger, out var logger);

        using (var blockingClient = new UdpClient(BusyTestPort))
        {
            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false, BusyTestPort))
                {
                    var isReceiving = telemetryClient.StartReceiving();

                    Assert.IsFalse(isReceiving, "Receiving on a port in use must fail!");
                    Assert.Contains(nameof(SocketException), telemetryClient.LastError ?? string.Empty, "The last error must hold the socket error!");

                    if (logger is not null)
                    {
                        Assert.Contains(nameof(TelemetryClientLog.ErrorStartingReceiving), logger.EventNames, "The failed start must be logged!");
                    }
                }
            }
        }
    }

    /// <summary>
    /// Test to verify that an enqueued replay packet is logged at trace level with a trace-enabled logger
    /// </summary>
    [TestMethod]
    public void TelemetryClientEnqueueReplayPacketTraceEnabledLogsPacket()
    {
        var applicationData = CreateApplicationData(true, out var logger);

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
            {
                var packet = CreatePacket(PacketTypes.Session, SessionId);

                telemetryClient.EnqueueReplayPacket(packet, packet.Length);

                Assert.IsNotNull(logger, "The application data must have a logger!");
                Assert.Contains(nameof(TelemetryClientLog.ReceivedTcpPacket), logger.EventNames, "The received replay packet must be logged at trace level!");
            }
        }
    }

    /// <summary>
    /// Test to verify that received UDP packets, a packet without header among them, are logged at trace level and that
    /// a packet without session id is processed with the last known session id and logged; a client without logger
    /// processes them all the same
    /// </summary>
    /// <param name="withLogger">Whether the application data has a logger</param>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TelemetryClientReceiveUdpPacketWithoutSessionIdLogsPacket(bool withLogger)
    {
        var applicationData = CreateApplicationData(withLogger, out var logger);

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, false, false, UdpTestPort))
            {
                Assert.IsTrue(telemetryClient.StartReceiving(), "The telemetry client must start receiving on the test port!");

                using (var sender = new UdpClient())
                {
                    var endPoint = new IPEndPoint(IPAddress.Loopback, UdpTestPort);

                    await sender.SendAsync(CreatePacket(PacketTypes.Session, 0), endPoint, TestContext.CancellationToken).ConfigureAwait(false);

                    // Too short for a packet header
                    await sender.SendAsync(new byte[4], endPoint, TestContext.CancellationToken).ConfigureAwait(false);
                }

                var timeout = DateTime.UtcNow.AddSeconds(10);

                while (applicationData.Statistics.TotalPacketsProcessed < 2 && DateTime.UtcNow < timeout)
                {
                    await Task.Delay(25, TestContext.CancellationToken).ConfigureAwait(false);
                }

                Assert.AreEqual(2, applicationData.Statistics.TotalPacketsProcessed, "Both received UDP packets must be processed!");

                if (logger is not null)
                {
                    Assert.Contains(nameof(TelemetryClientLog.ReceivedUdpPacket), logger.EventNames, "The received UDP packet must be logged at trace level!");
                    Assert.Contains(nameof(TelemetryClientLog.ProcessingPacket), logger.EventNames, "The processed packet must be logged at trace level!");
                    Assert.Contains(nameof(TelemetryClientLog.PacketWithoutSessionId), logger.EventNames, "The packet without session id must be logged!");
                }
            }
        }
    }

    /// <summary>
    /// Test to verify that the packet logging replaces the version, session and packet type tokens of the logging path
    /// with the packet's values and writes each packet into the directory of its type
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC4")]
    public async Task TelemetryClientPacketLoggingPacketTypeTokenWritesPacketIntoTypeDirectory()
    {
        (PacketTypes PacketType, string Directory)[] expectedDirectories = [
                                                                               (PacketTypes.LapData, "lapdata"),
                                                                               (PacketTypes.Motion, "motion"),
                                                                               (PacketTypes.Session, "session"),
                                                                               (PacketTypes.CarSetups, "car-setups"),
                                                                               (PacketTypes.CarDamage, "car-damage"),
                                                                               (PacketTypes.CarStatus, "car-status"),
                                                                               (PacketTypes.CarTelemetry, "car-telemetry"),
                                                                               (PacketTypes.Event, "event"),
                                                                               (PacketTypes.FinalClassification, "finalclassification"),
                                                                               (PacketTypes.LobbyInfo, "lobby"),
                                                                               (PacketTypes.Participants, "participants"),
                                                                               (PacketTypes.SessionHistory, "session-history"),
                                                                               (PacketTypes.TyreSets, "tyresets"),
                                                                               (PacketTypes.MotionEx, "motionex"),
                                                                               (PacketTypes.TimeTrial, "timetrial"),
                                                                               (PacketTypes.LapPositions, "lappositions"),
                                                                               (PacketTypes.CarTelemetry2, "car-telemetry-2"),
                                                                               (UnknownPacketType, "not-specified")
                                                                           ];

        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var sessionPath = Path.Combine(rootPath, $"{GameVersion}", $"{SessionId}");

        try
        {
            using (var serviceProvider = CreateServiceProvider(new F1ServerApplicationData()))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(rootPath, "#VERSION", "#session", "#PacketType");

                    foreach (var (packetType, _) in expectedDirectories)
                    {
                        var packet = CreatePacket(packetType, SessionId);

                        telemetryClient.EnqueueReplayPacket(packet, packet.Length);
                    }

                    var timeout = DateTime.UtcNow.AddSeconds(10);

                    while (CountFiles(sessionPath) < expectedDirectories.Length && DateTime.UtcNow < timeout)
                    {
                        await Task.Delay(25, TestContext.CancellationToken).ConfigureAwait(false);
                    }
                }
            }

            foreach (var (packetType, directory) in expectedDirectories)
            {
                Assert.HasCount(1, Directory.GetFiles(Path.Combine(sessionPath, directory)), $"The packet of type {packetType} must be written into the directory '{directory}'!");
            }
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that the packet logging writes every packet of a session into the same directory and adds one line
    /// per packet to the protocol file
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    public async Task TelemetryClientPacketLoggingProtocolNameWritesOneLinePerPacket()
    {
        const int packetCount = 2;

        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var sessionPath = Path.Combine(rootPath, $"{GameVersion}", $"{SessionId}");
        var protocolPath = Path.Combine(rootPath, $"protocol-{SessionId}.txt");

        try
        {
            using (var serviceProvider = CreateServiceProvider(new F1ServerApplicationData()))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(rootPath, "#version", "#session");
                    telemetryClient.PacketLoggingProtocolName = Path.Combine(rootPath, "protocol-#session.txt");

                    for (var packetIndex = 0; packetIndex < packetCount; packetIndex++)
                    {
                        var packet = CreatePacket(PacketTypes.LapData, SessionId);

                        telemetryClient.EnqueueReplayPacket(packet, packet.Length);
                    }

                    var timeout = DateTime.UtcNow.AddSeconds(10);

                    while (CountPacketLines(protocolPath) < packetCount && DateTime.UtcNow < timeout)
                    {
                        await Task.Delay(25, TestContext.CancellationToken).ConfigureAwait(false);
                    }
                }
            }

            Assert.HasCount(packetCount, Directory.GetFiles(sessionPath), "Every packet of the session must be written into the session directory!");
            Assert.AreEqual(packetCount, CountPacketLines(protocolPath), "The protocol must hold one packet line per packet!");
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that every session gets one session start line in its protocol file, before its packet lines
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task TelemetryClientPacketLoggingEverySessionWritesOneSessionStartLine()
    {
        const int packetsPerSession = 2;
        const ulong secondSessionId = SessionId + 1;

        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var firstProtocol = Path.Combine(rootPath, $"{GameVersion}", $"{SessionId}", "received-packets.log");
        var secondProtocol = Path.Combine(rootPath, $"{GameVersion}", $"{secondSessionId}", "received-packets.log");

        try
        {
            using (var serviceProvider = CreateServiceProvider(new F1ServerApplicationData()))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(rootPath, "#version", "#session", "#PacketType");
                    telemetryClient.PacketLoggingProtocolName = Path.Combine(rootPath, "#version", "#session", "received-packets.log");

                    for (var packetIndex = 0; packetIndex < packetsPerSession; packetIndex++)
                    {
                        var packet = CreatePacket(PacketTypes.LapData, SessionId);

                        telemetryClient.EnqueueReplayPacket(packet, packet.Length);
                    }

                    await WaitForAsync(() => CountPacketLines(firstProtocol) >= packetsPerSession, TestContext.CancellationToken).ConfigureAwait(false);

                    for (var packetIndex = 0; packetIndex < packetsPerSession; packetIndex++)
                    {
                        var packet = CreatePacket(PacketTypes.LapData, secondSessionId);

                        telemetryClient.EnqueueReplayPacket(packet, packet.Length);
                    }

                    await WaitForAsync(() => CountPacketLines(secondProtocol) >= packetsPerSession, TestContext.CancellationToken).ConfigureAwait(false);
                }
            }

            AssertOneSessionStartBeforePackets(firstProtocol, packetsPerSession);
            AssertOneSessionStartBeforePackets(secondProtocol, packetsPerSession);
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that the protocol file is written although its directory was not created by the packet path
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task TelemetryClientPacketLoggingProtocolInMissingDirectoryWritesLines()
    {
        const int packetCount = 2;

        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var protocolPath = Path.Combine(rootPath, "protocols", $"{SessionId}", "received-packets.log");

        try
        {
            using (var serviceProvider = CreateServiceProvider(new F1ServerApplicationData()))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(rootPath, "packets", "#version", "#session");
                    telemetryClient.PacketLoggingProtocolName = Path.Combine(rootPath, "protocols", "#session", "received-packets.log");

                    for (var packetIndex = 0; packetIndex < packetCount; packetIndex++)
                    {
                        var packet = CreatePacket(PacketTypes.LapData, SessionId);

                        telemetryClient.EnqueueReplayPacket(packet, packet.Length);
                    }

                    await WaitForAsync(() => CountPacketLines(protocolPath) >= packetCount, TestContext.CancellationToken).ConfigureAwait(false);
                }
            }

            Assert.AreEqual(packetCount, CountPacketLines(protocolPath), "The protocol must hold one packet line per packet although its directory did not exist!");
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that a packet without session id gets the last session id of a supported packet before it,
    /// set before the call returns, and that the missing id is still logged; without a predecessor and for an
    /// unsupported game version the id is neither inherited nor taken over
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TelemetryClientEnqueueReceivedPacketWithoutSessionIdInheritsLastSessionId()
    {
        var applicationData = CreateApplicationData(true, out var logger);

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
            {
                var withoutPredecessor = CreateReceivedPacket(CreatePacket(PacketTypes.Session, 0));
                var supported = CreateReceivedPacket(CreatePacket(PacketTypes.Session, SessionId));
                var unsupported = CreateReceivedPacket(CreatePacket(2027, PacketTypes.Session, SessionId + 5));
                var unsupportedWithoutId = CreateReceivedPacket(CreatePacket(2027, PacketTypes.Session, 0));
                var withPredecessor = CreateReceivedPacket(CreatePacket(PacketTypes.Session, 0));

                telemetryClient.EnqueueReceivedPacket(withoutPredecessor);

                Assert.AreEqual(0UL, withoutPredecessor.PacketHeader?.UniqueSessionId, "Without a predecessor the id must stay 0!");
                Assert.IsFalse(withoutPredecessor.IsSessionIdInherited, "Without a predecessor nothing is inherited!");

                telemetryClient.EnqueueReceivedPacket(supported);
                telemetryClient.EnqueueReceivedPacket(unsupported);
                telemetryClient.EnqueueReceivedPacket(unsupportedWithoutId);
                telemetryClient.EnqueueReceivedPacket(withPredecessor);

                Assert.AreEqual(SessionId, supported.PacketHeader?.UniqueSessionId, "A packet with an id keeps it!");
                Assert.IsFalse(supported.IsSessionIdInherited, "A packet with an id inherits nothing!");
                Assert.AreEqual(0UL, unsupportedWithoutId.PacketHeader?.UniqueSessionId, "A packet of an unsupported game version inherits nothing!");
                Assert.IsFalse(unsupportedWithoutId.IsSessionIdInherited, "A packet of an unsupported game version is not marked as inherited!");
                Assert.AreEqual(SessionId, withPredecessor.PacketHeader?.UniqueSessionId, "A packet of an unsupported game version must not become the last session id!");
                Assert.IsTrue(withPredecessor.IsSessionIdInherited, "The packet must be marked as inherited!");

                Assert.IsNotNull(logger, "The application data must have a logger!");
                Assert.AreEqual(3, logger.EventNames.Count(name => name == nameof(TelemetryClientLog.PacketWithoutSessionId)), "Every packet without session id must be logged, whatever its game version!");
            }
        }
    }

    /// <summary>
    /// Test to verify that a file packet without session id is logged as such, and a file packet with an id is not
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TelemetryClientReceiveDataFromFileWithoutSessionIdLogsWarning()
    {
        var applicationData = CreateApplicationData(true, out var logger);

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
            {
                telemetryClient.ReceiveDataFromFile(CreatePacket(PacketTypes.Session, SessionId));

                Assert.IsNotNull(logger, "The application data must have a logger!");
                Assert.DoesNotContain(nameof(TelemetryClientLog.PacketWithoutSessionId), logger.EventNames, "A packet with an id must not be logged as one without!");

                telemetryClient.ReceiveDataFromFile(CreatePacket(PacketTypes.Session, 0));

                Assert.ContainsSingle(name => name == nameof(TelemetryClientLog.PacketWithoutSessionId), logger.EventNames, "A packet without session id must be logged once!");
            }
        }
    }

    /// <summary>
    /// Test to verify that a packet shorter than a header is enqueued without exception and processed
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task TelemetryClientEnqueueReceivedPacketWithoutHeaderReachesProcessing()
    {
        var applicationData = new F1ServerApplicationData();

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, false, false, HeaderlessTestPort))
            {
                Assert.IsTrue(telemetryClient.StartReceiving(), "The telemetry client must start receiving on the test port!");

                var packetData = CreateReceivedPacket(new byte[4]);

                Assert.IsNull(packetData.PacketHeader, "A packet of four bytes must have no header!");

                telemetryClient.EnqueueReceivedPacket(packetData);

                await WaitForAsync(() => applicationData.Statistics.TotalPacketsProcessed >= 1, TestContext.CancellationToken).ConfigureAwait(false);

                Assert.AreEqual(1, applicationData.Statistics.TotalPacketsProcessed, "The packet without header must be processed!");
            }
        }
    }

    /// <summary>
    /// Test to verify that a packet without session id is written into the folder of the last session
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task TelemetryClientPacketLoggingPacketWithoutSessionIdWritesIntoLastSession()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var sessionPath = Path.Combine(rootPath, $"{GameVersion}", $"{SessionId}");

        try
        {
            using (var serviceProvider = CreateServiceProvider(new F1ServerApplicationData()))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(rootPath, "#version", "#session");

                    var packet = CreatePacket(PacketTypes.LapData, SessionId);

                    telemetryClient.EnqueueReplayPacket(packet, packet.Length);

                    packet = CreatePacket(PacketTypes.LapData, 0);

                    telemetryClient.EnqueueReplayPacket(packet, packet.Length);

                    await WaitForAsync(() => CountFiles(sessionPath) >= 2, TestContext.CancellationToken).ConfigureAwait(false);
                }
            }

            Assert.AreEqual(2, CountFiles(sessionPath), "The packet without session id must be written into the folder of the last session!");
            Assert.IsFalse(Directory.Exists(Path.Combine(rootPath, $"{GameVersion}", "0")), "No folder may be created for session id 0!");
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that a logging path that cannot be created keeps the error and logs it
    /// </summary>
    /// <param name="withLogger">Whether the application data has a logger</param>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TelemetryClientPacketLoggingPathNotCreatableKeepsError(bool withLogger)
    {
        var applicationData = CreateApplicationData(withLogger, out var logger);
        var blockingFile = Path.GetTempFileName();

        try
        {
            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    // A directory cannot be created below an existing file
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(blockingFile, "#session");

                    var packet = CreatePacket(PacketTypes.Session, SessionId);

                    telemetryClient.EnqueueReplayPacket(packet, packet.Length);

                    var timeout = DateTime.UtcNow.AddSeconds(10);

                    while (string.IsNullOrEmpty(telemetryClient.LastError) && DateTime.UtcNow < timeout)
                    {
                        await Task.Delay(25, TestContext.CancellationToken).ConfigureAwait(false);
                    }

                    // The exception type differs between platforms, the path it names does not
                    Assert.Contains(blockingFile, telemetryClient.LastError ?? string.Empty, "The last error must name the logging path that could not be created!");

                    if (logger is not null)
                    {
                        Assert.Contains(nameof(TelemetryClientLog.ErrorWritingPacketToFile), logger.EventNames, "The failed write must be logged!");
                    }
                }
            }
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    /// <summary>
    /// Test to verify that a session summary that cannot be written is logged and does not end in an unobserved exception
    /// </summary>
    /// <param name="withLogger">Whether the application data has a logger</param>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TelemetryClientSessionSummaryNotWritableLogsError(bool withLogger)
    {
        var applicationData = CreateApplicationData(withLogger, out var logger);
        var blockingFile = Path.GetTempFileName();

        try
        {
            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    // A directory cannot be created below an existing file
                    telemetryClient.PacketLoggingProtocolName = Path.Combine(blockingFile, "#session", "protocol.log");

                    // Two session changes make the first session the last one, which writes its summary
                    applicationData.Statistics.CheckChangeSession(SessionId, GameVersion);
                    applicationData.Statistics.CheckChangeSession(SessionId + 1, GameVersion);

                    if (logger is not null)
                    {
                        await WaitForAsync(() => logger.EventNames.Contains(nameof(TelemetryClientLog.ErrorWritingPacketToFile)), TestContext.CancellationToken).ConfigureAwait(false);

                        Assert.Contains(nameof(TelemetryClientLog.ErrorWritingPacketToFile), logger.EventNames, "The failed summary write must be logged!");
                    }
                    else
                    {
                        await Task.Delay(300, TestContext.CancellationToken).ConfigureAwait(false);

                        Assert.IsFalse(File.Exists(Path.Combine(blockingFile, $"{SessionId}", "protocol.log")), "Nothing may be written below a file!");
                    }
                }
            }
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    /// <summary>
    /// Test to verify that a change of the game version within the same session writes a session start line
    /// into the protocol of the new game version
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task TelemetryClientPacketLoggingGameVersionChangeWritesSessionStartLine()
    {
        const ushort otherGameVersion = 2024;

        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var firstProtocol = Path.Combine(rootPath, $"{GameVersion}", $"{SessionId}", "received-packets.log");
        var secondProtocol = Path.Combine(rootPath, $"{otherGameVersion}", $"{SessionId}", "received-packets.log");

        try
        {
            using (var serviceProvider = CreateServiceProvider(new F1ServerApplicationData()))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(rootPath, "#version", "#session", "#PacketType");
                    telemetryClient.PacketLoggingProtocolName = Path.Combine(rootPath, "#version", "#session", "received-packets.log");

                    var packet = CreatePacket(PacketTypes.LapData, SessionId);

                    telemetryClient.EnqueueReplayPacket(packet, packet.Length);

                    await WaitForAsync(() => CountPacketLines(firstProtocol) >= 1, TestContext.CancellationToken).ConfigureAwait(false);

                    packet = CreatePacket(otherGameVersion, PacketTypes.LapData, SessionId);

                    telemetryClient.EnqueueReplayPacket(packet, packet.Length);

                    await WaitForAsync(() => CountPacketLines(secondProtocol) >= 1, TestContext.CancellationToken).ConfigureAwait(false);
                }
            }

            AssertOneSessionStartBeforePackets(firstProtocol, 1);
            AssertOneSessionStartBeforePackets(secondProtocol, 1);
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that a packet without session id is enqueued without a logger, too
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TelemetryClientEnqueueReceivedPacketWithoutSessionIdAndLoggerIsEnqueued()
    {
        using (var serviceProvider = CreateServiceProvider(CreateApplicationData(false, out _)))
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
            {
                var packetData = CreateReceivedPacket(CreatePacket(PacketTypes.Session, 0));

                telemetryClient.EnqueueReceivedPacket(packetData);

                Assert.AreEqual(0UL, packetData.PacketHeader?.UniqueSessionId, "Without a predecessor the id must stay 0!");
                Assert.IsFalse(packetData.IsSessionIdInherited, "Without a predecessor nothing is inherited!");
            }
        }
    }

    /// <summary>
    /// Test to verify that the session summary is written into a protocol file, also one without directory part
    /// </summary>
    /// <param name="relativeName">Whether the protocol name has no directory part</param>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TelemetryClientSessionSummaryIsWrittenIntoProtocol(bool relativeName)
    {
        var applicationData = new F1ServerApplicationData();
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var fileName = $"summary-{Guid.NewGuid():N}-#session.log";
        var protocolName = relativeName ? fileName : Path.Combine(directory, fileName);
        var protocolFile = protocolName.Replace("#session", $"{SessionId}", StringComparison.Ordinal);

        try
        {
            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.PacketLoggingProtocolName = protocolName;

                    applicationData.Statistics.CheckChangeSession(SessionId, GameVersion);
                    applicationData.Statistics.CheckChangeSession(SessionId + 1, GameVersion);

                    await WaitForAsync(() => ReadText(protocolFile).Contains("Session finished", StringComparison.Ordinal), TestContext.CancellationToken).ConfigureAwait(false);

                    Assert.Contains("Session finished", ReadText(protocolFile), "The summary must end with the session finished line!");
                    Assert.Contains("Total packets received", ReadText(protocolFile), "The summary must hold the session metrics!");
                }
            }
        }
        finally
        {
            File.Delete(protocolFile);
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// Test to verify that the summary of a session follows the protocol lines of all its packets, also when the
    /// session changes while those packets are still waiting to be logged
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task TelemetryClientSessionSummaryWithLoggingBacklogFollowsAllPacketLines()
    {
        var applicationData = new F1ServerApplicationData();
        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var protocolPath = GetProtocolPath(rootPath, SessionId);

        try
        {
            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = CreateLoggingClient(serviceProvider, rootPath))
                {
                    EnqueuePackets(telemetryClient, SessionId, BacklogPacketCount);

                    applicationData.Statistics.CheckChangeSession(SessionId, GameVersion);
                    applicationData.Statistics.CheckChangeSession(SessionId + 1, GameVersion);

                    await WaitForAsync(() => CountPacketLines(protocolPath) >= BacklogPacketCount && ReadText(protocolPath).Contains("Session finished", StringComparison.Ordinal), TestContext.CancellationToken).ConfigureAwait(false);
                }
            }

            var lines = ReadText(protocolPath).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var lastPacketIndex = Array.FindLastIndex(lines, line => line.Contains("# Number:", StringComparison.Ordinal));
            var separatorIndex = Array.FindIndex(lines, line => line.StartsWith("-----", StringComparison.Ordinal));
            var totalIndex = Array.FindIndex(lines, line => line.StartsWith("Total packets received", StringComparison.Ordinal));
            var finishedIndex = Array.FindIndex(lines, line => line.Contains("# Session finished", StringComparison.Ordinal));

            Assert.AreEqual(BacklogPacketCount, CountPacketLines(protocolPath), "The protocol must hold one line per enqueued packet!");
            Assert.IsGreaterThan(lastPacketIndex, separatorIndex, "The summary separator must follow the last packet line!");
            Assert.IsGreaterThan(lastPacketIndex, totalIndex, "The session summary must follow the last packet line!");
            Assert.IsGreaterThan(lastPacketIndex, finishedIndex, "The session finished line must follow the last packet line!");
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that each summary shows the metrics of its own session, also when further sessions start before
    /// it is written
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task TelemetryClientSessionSummaryQuickSessionChangesKeepsOwnMetrics()
    {
        const int finishedSessionCount = 30;

        var applicationData = new F1ServerApplicationData();
        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var protocolPaths = Enumerable.Range(0, finishedSessionCount)
                                      .Select(sessionIndex => GetProtocolPath(rootPath, SessionId + (ulong)sessionIndex))
                                      .ToArray();
        var expectedTotals = Enumerable.Range(1, finishedSessionCount)
                                       .Select(total => total.ToString(CultureInfo.InvariantCulture))
                                       .ToArray();

        try
        {
            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = CreateLoggingClient(serviceProvider, rootPath))
                {
                    EnqueuePackets(telemetryClient, SessionId, BacklogPacketCount);

                    ChangeThroughSessions(applicationData.Statistics, finishedSessionCount);

                    await WaitForAsync(() => Array.TrueForAll(protocolPaths, path => ReadText(path).Contains("Session finished", StringComparison.Ordinal)), TestContext.CancellationToken).ConfigureAwait(false);
                }
            }

            var totals = protocolPaths.Select(ReadSummaryTotal).ToArray();

            Assert.AreSequenceEqual(expectedTotals, totals, $"Each summary must show the packets of its own session, found: {string.Join(", ", totals)}");
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that a session summary that cannot be written is logged and neither stops the logging of
    /// further packets nor counts as a logged packet
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task TelemetryClientSessionSummaryNotWritableKeepsLoggingPackets()
    {
        const ulong nextSessionId = SessionId + 1;

        var applicationData = CreateApplicationData(true, out var logger);
        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var sessionPath = Path.Combine(rootPath, "packets", $"{nextSessionId}");
        var protocolPath = GetProtocolPath(rootPath, nextSessionId);

        try
        {
            // A directory at the path of the protocol file makes the summary fail. No packet of this session is
            // enqueued, so nothing else can log the error
            Directory.CreateDirectory(GetProtocolPath(rootPath, SessionId));

            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = CreateLoggingClient(serviceProvider, rootPath))
                {
                    applicationData.Statistics.CheckChangeSession(SessionId, GameVersion);
                    applicationData.Statistics.CheckChangeSession(nextSessionId, GameVersion);

                    EnqueuePackets(telemetryClient, nextSessionId, 1);

                    await WaitForAsync(() => CountPacketLines(protocolPath) >= 1, TestContext.CancellationToken).ConfigureAwait(false);
                }
            }

            Assert.IsNotNull(logger, "The application data must have a logger!");
            Assert.Contains(nameof(TelemetryClientLog.ErrorWritingPacketToFile), logger.EventNames, "The failed summary write must be logged!");
            Assert.AreEqual(1, CountFiles(sessionPath), "The packet logged after the failed summary must get its file!");
            Assert.AreEqual(1, CountPacketLines(protocolPath), "The packet logged after the failed summary must get its protocol line!");
            Assert.AreEqual(1, applicationData.Statistics.TotalPacketsLogged, "A summary must not count as a logged packet!");
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    /// <summary>
    /// Test to verify that a packet file is written although the session start line cannot be written into the protocol
    /// </summary>
    /// <returns>A task representing the asynchronous operation</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task TelemetryClientPacketLoggingProtocolNotOpenableStillWritesPacketFile()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var sessionPath = Path.Combine(rootPath, "packets", $"{SessionId}");

        try
        {
            // A directory at the path of the protocol file makes opening the protocol fail
            Directory.CreateDirectory(Path.Combine(rootPath, $"protocol-{SessionId}.log"));

            var applicationData = CreateApplicationData(true, out var logger);

            using (var serviceProvider = CreateServiceProvider(applicationData))
            {
                using (var telemetryClient = new TelemetryClient(serviceProvider, false, false))
                {
                    telemetryClient.UsePacketLogging = true;
                    telemetryClient.PacketLoggingPath = Path.Combine(rootPath, "packets", "#session");
                    telemetryClient.PacketLoggingProtocolName = Path.Combine(rootPath, "protocol-#session.log");

                    var packet = CreatePacket(PacketTypes.LapData, SessionId);

                    telemetryClient.EnqueueReplayPacket(packet, packet.Length);

                    await WaitForAsync(() => string.IsNullOrEmpty(telemetryClient.LastError) == false, TestContext.CancellationToken).ConfigureAwait(false);

                    Assert.IsFalse(string.IsNullOrEmpty(telemetryClient.LastError), "The failed start line write must be kept as last error!");
                    Assert.IsNotNull(logger, "The application data must have a logger!");
                    Assert.Contains(nameof(TelemetryClientLog.ErrorWritingPacketToFile), logger.EventNames, "The failed write must be logged!");
                    Assert.AreEqual(1, CountFiles(sessionPath), "The packet file must be written before the start line is attempted!");
                }
            }
        }
        finally
        {
            DeleteDirectory(rootPath);
        }
    }

    #endregion // Methods
}