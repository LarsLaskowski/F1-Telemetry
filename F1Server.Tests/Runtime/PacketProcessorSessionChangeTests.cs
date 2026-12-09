using F1Server.Data;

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

    #endregion // Constants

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

    #endregion // Methods
}