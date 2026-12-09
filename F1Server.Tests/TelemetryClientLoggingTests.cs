using System.Buffers.Binary;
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
    /// Game version written into the crafted packet headers
    /// </summary>
    private const ushort GameVersion = 2025;

    /// <summary>
    /// Session id written into the crafted packet headers
    /// </summary>
    private const ulong SessionId = 722722;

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
        var packet = new byte[ConstData.F12023HeaderSize];

        BinaryPrimitives.WriteUInt16LittleEndian(packet, GameVersion);

        // The header stores the packet id, which is the packet type minus one
        packet[6] = (byte)((int)packetType - 1);

        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(7), sessionId);

        return packet;
    }

    /// <summary>
    /// Counts the lines of a file that may still be written to, or returns 0 if it does not exist yet
    /// </summary>
    /// <param name="path">Path of the file</param>
    /// <returns>Number of lines</returns>
    private static int CountLines(string path)
    {
        if (File.Exists(path) == false)
        {
            return 0;
        }

        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd()
                             .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                             .Length;
            }
        }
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
                                                                               (PacketTypes.CarTelemetry2, "not-specified")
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

                    while (CountLines(protocolPath) < packetCount && DateTime.UtcNow < timeout)
                    {
                        await Task.Delay(25, TestContext.CancellationToken).ConfigureAwait(false);
                    }
                }
            }

            Assert.HasCount(packetCount, Directory.GetFiles(sessionPath), "Every packet of the session must be written into the session directory!");
            Assert.AreEqual(packetCount, CountLines(protocolPath), "The protocol must hold one line per packet!");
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

    #endregion // Methods
}