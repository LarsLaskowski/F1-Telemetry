using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Data;
using F1Server.Service.Runtime;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Creates the packet processors and the recorded packets shared by the packet processor session tests
/// </summary>
internal static class PacketProcessorTestPackets
{
    #region Constants

    /// <summary>
    /// Offset of the unique session identifier inside the packet header
    /// </summary>
    private const int SessionIdOffset = 7;

    /// <summary>
    /// Offset of the four character event code of an F1 2025 event packet
    /// </summary>
    private const int EventCodeOffset = 29;

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Creates a packet processor with an isolated service provider and database usage
    /// </summary>
    /// <param name="appData">Application data shared with the packet processor</param>
    /// <returns>Packet processor instance</returns>
    public static PacketProcessor CreatePacketProcessor(F1ServerApplicationData appData)
    {
        return new PacketProcessor(CreateServiceProvider(appData), true);
    }

    /// <summary>
    /// Creates the isolated service provider of a packet processor
    /// </summary>
    /// <param name="appData">Application data shared with the packet processor</param>
    /// <returns>Service provider</returns>
    public static IServiceProvider CreateServiceProvider(F1ServerApplicationData appData)
    {
        var services = new ServiceCollection();

        services.AddSingleton(appData);
        services.AddSingleton(new PacketAnalyzer());

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Reads a sample packet file, replaces its unique session identifier and applies an optional modification
    /// </summary>
    /// <param name="fileName">Name of the sample packet file</param>
    /// <param name="sessionId">Unique session identifier the packet gets, all packets of a session need the same one</param>
    /// <param name="modifyRawData">Optional modification of the raw packet data</param>
    /// <returns>Received packet data</returns>
    public static ReceivedPacketData GetPacketData(string fileName, ulong sessionId, Action<byte[]>? modifyRawData = null)
    {
        var rawData = File.ReadAllBytes(Path.Combine("SampleData", fileName));

        // All packets have to belong to the same session, otherwise the processor starts a new one
        BitConverter.TryWriteBytes(rawData.AsSpan(SessionIdOffset), sessionId);

        modifyRawData?.Invoke(rawData);

        var packetData = new ReceivedPacketData();

        packetData.SetRawData(rawData);

        Assert.IsNotNull(packetData.PacketHeader, $"Header of {fileName} could not be parsed!");
        Assert.AreEqual(sessionId, packetData.PacketHeader.UniqueSessionId, $"Session identifier of {fileName} was not replaced!");

        return packetData;
    }

    /// <summary>
    /// Creates the session end event packet (<c>SEND</c>) of a session, built from the session start event sample
    /// </summary>
    /// <param name="sessionId">Unique session identifier the packet gets</param>
    /// <returns>Received packet data</returns>
    public static ReceivedPacketData GetSessionEndPacket(ulong sessionId)
    {
        return GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", sessionId, raw => "SEND"u8.CopyTo(raw.AsSpan(EventCodeOffset)));
    }

    /// <summary>
    /// Starts a recorded session with the session start event and the first session packet and checks that it was stored
    /// </summary>
    /// <param name="packetProcessor">Packet processor receiving the packets</param>
    /// <param name="sessionId">Unique session identifier of the started session</param>
    /// <returns>Database id of the started session</returns>
    public static long StartSession(PacketProcessor packetProcessor, ulong sessionId)
    {
        Assert.IsTrue(packetProcessor.ProcessPacket(GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", sessionId)), "Session start event not correctly processed!");
        Assert.IsTrue(packetProcessor.ProcessPacket(GetPacketData("F1-2025-MelbourneRace-SessionFirst.packet", sessionId)), "Session packet not correctly processed!");
        Assert.IsNotNull(packetProcessor.Session, "No session runtime data after the session packet!");
        Assert.AreNotEqual(0, packetProcessor.Session.SessionDbId, "Session was not stored in the database!");

        return packetProcessor.Session.SessionDbId;
    }

    #endregion // Methods
}