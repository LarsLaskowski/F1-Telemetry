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

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Creates a packet processor with an isolated service provider and database usage
    /// </summary>
    /// <param name="appData">Application data shared with the packet processor</param>
    /// <returns>Packet processor instance</returns>
    public static PacketProcessor CreatePacketProcessor(F1ServerApplicationData appData)
    {
        var services = new ServiceCollection();

        services.AddSingleton(appData);
        services.AddSingleton(new PacketAnalyzer());

        return new PacketProcessor(services.BuildServiceProvider(), true);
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

    #endregion // Methods
}