using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Service.Runtime;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Tests of the final classification and the hold-back of packets at the end of a session
/// </summary>
[TestClass]
public class PacketProcessorSessionEndTests
{
    #region Constants

    /// <summary>
    /// Unique session identifier of the test storing the final classification
    /// </summary>
    private const ulong ClassificationSessionId = 4915491549154940;

    /// <summary>
    /// Unique session identifier of the test checking that nothing is held back after the final classification
    /// </summary>
    private const ulong NoHoldBackSessionId = 4915491549154941;

    /// <summary>
    /// Unique session identifier of the finished session of the test releasing held back packets
    /// </summary>
    private const ulong ReleaseFirstSessionId = 4915491549154942;

    /// <summary>
    /// Unique session identifier of the session started after the finished session
    /// </summary>
    private const ulong ReleaseSecondSessionId = 4915491549154943;

    /// <summary>
    /// Unique session identifier of the test whose held back packets are released by the final classification
    /// </summary>
    private const ulong FinalClassificationReleaseSessionId = 4915491549154944;

    /// <summary>
    /// Unique session identifier of the test sending a final classification without a running session
    /// </summary>
    private const ulong NoSessionClassificationSessionId = 4915491549154945;

    /// <summary>
    /// Offset of the car index inside a F1 2025 session history packet
    /// </summary>
    private const int HistoryCarIndexOffset = 29;

    /// <summary>
    /// Car index of the participant stored by the sample participants packet
    /// </summary>
    private const byte ParticipantCarIndex = 19;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Processes the participants packet of a recorded session and checks that it was processed
    /// </summary>
    /// <param name="packetProcessor">Packet processor receiving the packet</param>
    /// <param name="sessionId">Unique session identifier of the running session</param>
    private static void ProcessParticipants(PacketProcessor packetProcessor, ulong sessionId)
    {
        Assert.IsTrue(packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-Participants.packet", sessionId)), "Participants packet not correctly processed!");
        Assert.IsNotNull(packetProcessor.Session, "No session runtime data after the participants packet!");
        Assert.IsTrue(packetProcessor.Session.HasParticipants, "The participants were not stored!");
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// A final classification packet that finishes the session must be stored for the participants
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void PacketProcessorProcessPacketFinalClassificationEndingSessionStoresClassification()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            var sessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, ClassificationSessionId);

            ProcessParticipants(packetProcessor, ClassificationSessionId);

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-FinalClassification.packet", ClassificationSessionId));

            Assert.IsNotNull(packetProcessor.Session, "No session runtime data!");
            Assert.IsTrue(packetProcessor.Session.IsFinished, "The final classification must finish the session!");
            Assert.IsTrue(string.IsNullOrWhiteSpace(packetProcessor.LastError), $"Storing the final classification must not report an error: {packetProcessor.LastError}");

            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                var classificationCount = dbFactory.GetRepository<FinalClassificationRepository>()?.GetQuery()?.Count(f => f.SessionId == sessionDbId);

                Assert.IsNotNull(classificationCount, "Final classification query should be resolvable!");
                Assert.IsGreaterThan(0, classificationCount.Value, "The final classification packet that ends the session must store classification rows!");
            }
        }
    }

    /// <summary>
    /// After a final classification packet finished the session, later packets must not be held back
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void PacketProcessorProcessPacketAfterFinalClassificationEndingSessionHoldsNothingBack()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            PacketProcessorTestPackets.StartSession(packetProcessor, NoHoldBackSessionId);

            ProcessParticipants(packetProcessor, NoHoldBackSessionId);

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-FinalClassification.packet", NoHoldBackSessionId));

            Assert.IsNotNull(packetProcessor.Session, "No session runtime data!");
            Assert.IsTrue(packetProcessor.Session.IsFinished, "The final classification must finish the session!");
            Assert.AreEqual(0, packetProcessor.QueuedPackets, "The final classification packet itself must not start the hold-back!");

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-SessionHistory.packet", NoHoldBackSessionId));

            Assert.AreEqual(0, packetProcessor.QueuedPackets, "A packet after the final classification must not be held back!");
        }
    }

    /// <summary>
    /// Packets held back after a session end event must be evaluated against the finished session and released by the
    /// first packet of another session, which is then recorded
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void PacketProcessorProcessPacketNewSessionAfterSessionEndReleasesHeldBackPackets()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            var finishedSessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, ReleaseFirstSessionId);

            ProcessParticipants(packetProcessor, ReleaseFirstSessionId);

            var liveData = packetProcessor.Session!.Participants[ParticipantCarIndex].LiveData;

            Assert.IsNotNull(liveData, "The stored participant must provide live data!");

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetSessionEndPacket(ReleaseFirstSessionId));

            Assert.IsNotNull(packetProcessor.Session, "No session runtime data!");
            Assert.IsTrue(packetProcessor.Session.IsFinished, "The session end event must finish the session!");

            // The history of the stored participant: the evaluated laps show up as laps driven of its live data
            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-SessionHistory.packet", ReleaseFirstSessionId, raw => raw[HistoryCarIndexOffset] = ParticipantCarIndex));

            Assert.AreEqual(1, packetProcessor.QueuedPackets, "The session history packet after the session end event must be held back!");
            Assert.AreEqual(0, liveData.LapsDriven, "A held back packet must not be evaluated before it is released!");

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", ReleaseSecondSessionId));

            Assert.AreEqual(0, packetProcessor.QueuedPackets, "The first packet of another session must release the held back packets!");
            Assert.IsGreaterThan(0, liveData.LapsDriven, "The held back packet must be evaluated against the finished session, not discarded!");

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-SessionFirst.packet", ReleaseSecondSessionId));

            Assert.AreEqual(0, packetProcessor.QueuedPackets, "The new session must not be held back!");
            Assert.IsNotNull(packetProcessor.Session, "The new session must provide runtime data!");
            Assert.AreNotEqual(0, packetProcessor.Session.SessionDbId, "The new session must be recorded!");
            Assert.AreNotEqual(finishedSessionDbId, packetProcessor.Session.SessionDbId, "The new session must not be the finished one!");
        }
    }

    /// <summary>
    /// Packets held back after a session end event must be evaluated by the final classification packet of the same session
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void PacketProcessorProcessPacketFinalClassificationAfterSessionEndEvaluatesHeldBackPackets()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            PacketProcessorTestPackets.StartSession(packetProcessor, FinalClassificationReleaseSessionId);

            ProcessParticipants(packetProcessor, FinalClassificationReleaseSessionId);

            var liveData = packetProcessor.Session!.Participants[ParticipantCarIndex].LiveData;

            Assert.IsNotNull(liveData, "The stored participant must provide live data!");

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetSessionEndPacket(FinalClassificationReleaseSessionId));
            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-SessionHistory.packet", FinalClassificationReleaseSessionId, raw => raw[HistoryCarIndexOffset] = ParticipantCarIndex));

            Assert.AreEqual(1, packetProcessor.QueuedPackets, "The session history packet after the session end event must be held back!");
            Assert.AreEqual(0, liveData.LapsDriven, "A held back packet must not be evaluated before it is released!");

            var isProcessed = packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-FinalClassification.packet", FinalClassificationReleaseSessionId));

            Assert.IsTrue(isProcessed, "The final classification packet must be processed!");
            Assert.AreEqual(0, packetProcessor.QueuedPackets, "The final classification packet must end the hold-back!");
            Assert.IsGreaterThan(0, liveData.LapsDriven, "The held back packet must be evaluated once the final classification arrives!");
        }
    }

    /// <summary>
    /// A final classification packet without a running session must be ignored without an error
    /// </summary>
    [TestMethod]
    public void PacketProcessorProcessPacketFinalClassificationWithoutSessionReportsNoError()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-FinalClassification.packet", NoSessionClassificationSessionId));

            Assert.IsNull(packetProcessor.Session, "A final classification must not create a session!");
            Assert.AreEqual(0, packetProcessor.QueuedPackets, "A final classification without a session must not hold packets back!");
            Assert.IsTrue(string.IsNullOrWhiteSpace(packetProcessor.LastError), $"A final classification without a session must not report an error: {packetProcessor.LastError}");
        }
    }

    #endregion // Methods
}