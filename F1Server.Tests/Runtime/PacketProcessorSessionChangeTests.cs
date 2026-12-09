using F1Server.Data;
using F1Server.Service.Runtime;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Tests of the session list and live session changes the packet processor makes when a session finishes or a new
/// session starts
/// </summary>
[TestClass]
public class PacketProcessorSessionChangeTests
{
    #region Constants

    /// <summary>
    /// Unique session identifier used by these tests to work on an own database session
    /// </summary>
    private const ulong TestSessionId = 4915491549154916;

    /// <summary>
    /// Unique session identifier of the first session of the test replacing the live session data
    /// </summary>
    private const ulong FirstLiveSessionId = 4915491549154919;

    /// <summary>
    /// Unique session identifier of the second session of the test replacing the live session data
    /// </summary>
    private const ulong SecondLiveSessionId = 4915491549154920;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Starts a recorded session and checks that it was stored
    /// </summary>
    /// <param name="packetProcessor">Packet processor receiving the packets</param>
    /// <param name="sessionId">Unique session identifier of the started session</param>
    private static void StartSession(PacketProcessor packetProcessor, ulong sessionId)
    {
        Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", sessionId)), "Session start event not correctly processed!");
        Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-SessionFirst.packet", sessionId)), "Session packet not correctly processed!");
        Assert.IsNotNull(packetProcessor.Session, "No session runtime data after the session packet!");
        Assert.AreNotEqual(0, packetProcessor.Session.SessionDbId, "Session was not stored in the database!");
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Finishing a session must increment the session list version, because the session enters the list
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void PacketProcessorProcessPacketFinishedSessionInvalidatesSessionList()
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(appData))
        {
            Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", TestSessionId)), "Session start event not correctly processed!");
            Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-SessionFirst.packet", TestSessionId)), "Session packet not correctly processed!");
            Assert.IsNotNull(packetProcessor.Session, "No session runtime data after the session packet!");
            Assert.IsFalse(packetProcessor.Session.IsFinished, "The session must not be finished before the final classification!");

            var versionBeforeFinish = appData.SessionListVersion;

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-FinalClassification.packet", TestSessionId));

            Assert.IsNotNull(packetProcessor.Session, "The finished session runtime data must stay until the next session!");
            Assert.IsTrue(packetProcessor.Session.IsFinished, "The final classification must finish the session!");
            Assert.AreEqual(versionBeforeFinish + 1, appData.SessionListVersion, "Finishing a session must increment the session list version once!");
        }
    }

    /// <summary>
    /// Starting a new recorded session must replace the live session id and data of the previous session
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketProcessorProcessPacketNewSessionReplacesLiveSessionData()
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(appData))
        {
            StartSession(packetProcessor, FirstLiveSessionId);

            var firstLiveSessionId = appData.LiveSessionId;
            var firstLiveSessionData = appData.LiveSessionData;

            Assert.AreNotEqual(0, firstLiveSessionId, "The first session must be the live session!");
            Assert.IsNotNull(firstLiveSessionData, "The first session must provide live session data!");

            StartSession(packetProcessor, SecondLiveSessionId);

            Assert.AreNotEqual(0, appData.LiveSessionId, "The second session must be the live session!");
            Assert.AreNotEqual(firstLiveSessionId, appData.LiveSessionId, "The live session id must be replaced by the new session!");
            Assert.IsNotNull(appData.LiveSessionData, "The new session must provide live session data!");
            Assert.AreNotSame(firstLiveSessionData, appData.LiveSessionData, "The live session data of the previous session must be replaced!");
            Assert.AreEqual(packetProcessor.Session!.SessionDbId, appData.LiveSessionData.DbId, "The live session data must belong to the new session!");
        }
    }

    #endregion // Methods
}