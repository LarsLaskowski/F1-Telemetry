using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Tests of the handling of packets of unsupported game versions in the packet processor
/// </summary>
[TestClass]
public class PacketProcessorGameVersionTests
{
    #region Constants

    /// <summary>
    /// Unique session identifier of the recorded session, so the test works on an own session
    /// </summary>
    private const ulong RecordedSessionId = 4915491549154930;

    /// <summary>
    /// Session identifier of the packet of the unsupported game version
    /// </summary>
    private const ulong StraySessionId = 4915491549154931;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a received packet whose header has the given game version, packet type and session id
    /// </summary>
    /// <param name="gameVersion">Game version of the header</param>
    /// <param name="packetType">Packet type of the header</param>
    /// <param name="sessionId">Session id of the header</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData CreatePacket(ushort gameVersion, PacketTypes packetType, ulong sessionId)
    {
        var rawData = new byte[ConstData.F12025HeaderSize];

        BitConverter.TryWriteBytes(rawData.AsSpan(0), gameVersion);

        var packetData = new ReceivedPacketData();

        packetData.SetRawData(rawData);

        Assert.IsNotNull(packetData.PacketHeader, $"The header of game version {gameVersion} could not be parsed!");

        packetData.PacketHeader.PacketType = packetType;
        packetData.PacketHeader.UniqueSessionId = sessionId;

        return packetData;
    }

    /// <summary>
    /// Counts the registered game versions with the given version number
    /// </summary>
    /// <param name="gameVersion">Game version number</param>
    /// <returns>Number of entries</returns>
    private static int CountGameVersions(int gameVersion)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            return dbFactory.GetRepository<GameVersionRepository>()?.GetQuery()?.Count(g => g.Version == gameVersion) ?? 0;
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that a packet of an unsupported game version is ignored without an error and registers no game version
    /// </summary>
    /// <param name="gameVersion">Game version of the packet</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow((ushort)2018)]
    [DataRow((ushort)2027)]
    public void PacketProcessorProcessPacketUnsupportedGameVersionRegistersNoGame(ushort gameVersion)
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            var isProcessed = packetProcessor.ProcessPacket(CreatePacket(gameVersion, PacketTypes.Session, StraySessionId));

            Assert.IsFalse(isProcessed, $"A packet of game version {gameVersion} must not be processed!");
            Assert.IsTrue(string.IsNullOrEmpty(packetProcessor.LastError), $"Ignoring game version {gameVersion} must not report an error: {packetProcessor.LastError}");
            Assert.AreEqual(0, packetProcessor.CurrentGame, "The current game must stay unchanged!");
            Assert.IsNull(packetProcessor.CurrentGameInfo, "No game information may be created!");
            Assert.AreEqual(0, CountGameVersions(gameVersion), $"Game version {gameVersion} must not be registered!");
        }
    }

    /// <summary>
    /// Test to verify that a packet of an unsupported game version with another session id between the packets of a
    /// recorded session keeps the session and its active state
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void PacketProcessorProcessPacketUnsupportedGameVersionKeepsRecordedSession()
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(appData))
        {
            Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", RecordedSessionId)), "Session start event not correctly processed!");
            Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-SessionFirst.packet", RecordedSessionId)), "Session packet not correctly processed!");

            var session = packetProcessor.Session;
            var wasActive = appData.IsActiveSession;

            Assert.IsNotNull(session, "No session runtime data after the session packet!");
            Assert.IsTrue(wasActive, "The recorded session must be active!");

            var isProcessed = packetProcessor.ProcessPacket(CreatePacket(2027, PacketTypes.CarDamage, StraySessionId));

            Assert.IsFalse(isProcessed, "The packet of the unsupported game version must not be processed!");
            Assert.AreSame(session, packetProcessor.Session, "The recorded session must be kept!");
            Assert.AreEqual(wasActive, appData.IsActiveSession, "The session must stay active!");
            Assert.AreEqual(2025, packetProcessor.CurrentGame, "The current game must stay unchanged!");
            Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-Session.packet", RecordedSessionId)), "The next packet of the session must still be processed!");
            Assert.AreSame(session, packetProcessor.Session, "The recorded session must still be kept after the next packet!");
            Assert.IsTrue(appData.IsActiveSession, "The session must still be active after the next packet!");
        }
    }

    #endregion // Methods
}