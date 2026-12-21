using F1Server.Core.Data;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Service.Runtime;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Tests of the packet processor when the removal of an invalid session fails
/// </summary>
[TestClass]
public class PacketProcessorFailedRemovalTests
{
    #region Constants

    /// <summary>
    /// Offset of the team identifier of the first participant inside a F1 2025 participants packet
    /// </summary>
    private const int FirstParticipantTeamIdOffset = 33;

    /// <summary>
    /// Team identifier used by the game for an online session
    /// </summary>
    private const byte NetworkGameTeamId = 41;

    /// <summary>
    /// Unique session identifier of the test with a reported removal failure
    /// </summary>
    private const ulong ReportedFailureSessionId = 7440000000000001;

    /// <summary>
    /// Unique session identifier of the test with a removal that throws
    /// </summary>
    private const ulong ThrowingFailureSessionId = 7440000000000002;

    /// <summary>
    /// Unique session identifier of the test retrying with the next participants packet
    /// </summary>
    private const ulong RetrySessionId = 7440000000000003;

    /// <summary>
    /// Unique session identifier of the failed session of the test whose retry succeeds with the next session
    /// </summary>
    private const ulong RemovedPreviousSessionId = 7440000000000004;

    /// <summary>
    /// Unique session identifier of the next session of the test whose retry succeeds
    /// </summary>
    private const ulong RemovedNextSessionId = 7440000000000005;

    /// <summary>
    /// Unique session identifier of the failed session of the test whose retry fails too
    /// </summary>
    private const ulong KeptPreviousSessionId = 7440000000000006;

    /// <summary>
    /// Unique session identifier of the next session of the test whose retry fails too
    /// </summary>
    private const ulong KeptNextSessionId = 7440000000000007;

    /// <summary>
    /// Unique session identifier of the test sending the session end event
    /// </summary>
    private const ulong SessionEndSessionId = 7440000000000008;

    /// <summary>
    /// Unique session identifier of the test sending a final classification
    /// </summary>
    private const ulong FinalClassificationSessionId = 7440000000000009;

    /// <summary>
    /// Unique session identifier of the test sending a session packet after a failed removal
    /// </summary>
    private const ulong SessionPacketSessionId = 7440000000000010;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Processes a participants packet of an online session, which marks the running session as invalid
    /// </summary>
    /// <param name="packetProcessor">Packet processor receiving the packet</param>
    /// <param name="sessionId">Unique session identifier of the running session</param>
    private static void ProcessNetworkGameParticipants(PacketProcessor packetProcessor, ulong sessionId)
    {
        packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-Participants.packet", sessionId, raw => raw[FirstParticipantTeamIdOffset] = NetworkGameTeamId));
    }

    /// <summary>
    /// Checks that nothing of a session is live
    /// </summary>
    /// <param name="appData">Application data of the packet processor</param>
    /// <param name="moment">Packet after which the check runs</param>
    private static void AssertNothingIsLive(F1ServerApplicationData appData, string moment)
    {
        Assert.AreEqual(0, appData.LiveSessionId, $"A session whose removal failed must have no live session id after {moment}!");
        Assert.IsNull(appData.LiveSessionData, $"A session whose removal failed must provide no live session data after {moment}!");
        Assert.IsNull(appData.LivePositions, $"A session whose removal failed must provide no live positions after {moment}!");
        Assert.IsFalse(appData.IsLiveSession, $"A session whose removal failed must not be live after {moment}!");
    }

    /// <summary>
    /// Counts the stored sessions with the given database id
    /// </summary>
    /// <param name="sessionDbId">Database id of the session</param>
    /// <param name="isFinished">Restrict the count to finished sessions?</param>
    /// <returns>Number of sessions</returns>
    private static int CountSessions(long sessionDbId, bool isFinished = false)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<SessionRepository>();

            Assert.IsNotNull(repository, "Session repository should be resolvable!");

            var sessions = repository.GetQuery()!.Where(s => s.Id == sessionDbId);

            return isFinished
                       ? sessions.Count(s => s.DbIsFinished != 0)
                       : sessions.Count();
        }
    }

    /// <summary>
    /// Ends a session whose removal failed with the given packet and checks that it was not finished
    /// </summary>
    /// <param name="sessionId">Unique session identifier of the session</param>
    /// <param name="endPacket">Packet ending the session</param>
    private static void AssertEndPacketDoesNotFinishSession(ulong sessionId, ReceivedPacketData endPacket)
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = new FailingRemovalPacketProcessor(appData, int.MaxValue))
        {
            var sessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, sessionId);

            ProcessNetworkGameParticipants(packetProcessor, sessionId);

            var versionBeforeEnd = appData.SessionListVersion;

            packetProcessor.ProcessPacket(endPacket);

            Assert.IsNotNull(packetProcessor.Session, "The session whose removal is due must still be the runtime session!");
            Assert.IsFalse(packetProcessor.Session.IsFinished, "A session whose removal is due must not be finished!");
            Assert.AreEqual(1, CountSessions(sessionDbId), "The session whose removal failed must still be stored!");
            Assert.AreEqual(0, CountSessions(sessionDbId, true), "A session whose removal is due must not be stored as finished!");
            Assert.AreEqual(versionBeforeEnd, appData.SessionListVersion, "The end of a session whose removal is due must not change the session list version!");
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// A failed removal must keep the live data cleared, also with the following packets of the session
    /// </summary>
    /// <param name="isThrowing">Does the removal throw instead of reporting the failure?</param>
    /// <param name="sessionId">Unique session identifier of the data row</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(false, ReportedFailureSessionId)]
    [DataRow(true, ThrowingFailureSessionId)]
    public void PacketProcessorProcessPacketFailedRemovalKeepsLiveSessionCleared(bool isThrowing, ulong sessionId)
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = new FailingRemovalPacketProcessor(appData, int.MaxValue, isThrowing))
        {
            var sessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, sessionId);

            appData.LivePositions = new LivePositionsData
                                    {
                                        SessionDbId = sessionDbId
                                    };

            Assert.IsNotNull(appData.LivePositions, "The live positions must be set before the removal fails!");

            ProcessNetworkGameParticipants(packetProcessor, sessionId);

            Assert.AreEqual(1, packetProcessor.RemovalAttemptCount, "The online session must be removed once!");
            AssertNothingIsLive(appData, "the participants packet");

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Session.packet", sessionId));

            AssertNothingIsLive(appData, "a further session packet");
        }
    }

    /// <summary>
    /// The next participants packet of the session must try a failed removal again
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void PacketProcessorProcessPacketNextParticipantsAfterFailedRemovalRemovesSession()
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = new FailingRemovalPacketProcessor(appData, 1))
        {
            var sessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, RetrySessionId);

            ProcessNetworkGameParticipants(packetProcessor, RetrySessionId);

            var versionBeforeRetry = appData.SessionListVersion;

            ProcessNetworkGameParticipants(packetProcessor, RetrySessionId);

            Assert.AreEqual(2, packetProcessor.RemovalAttemptCount, "The next participants packet must try the removal again!");
            Assert.IsNull(packetProcessor.Session, "Session runtime data was not cleared after the successful retry!");
            Assert.AreEqual(0, CountSessions(sessionDbId), "The successful retry must remove the session from the database!");
            Assert.AreEqual(versionBeforeRetry + 1, appData.SessionListVersion, "The successful retry must increment the session list version once!");
        }
    }

    /// <summary>
    /// A packet other than a participants packet must not try a failed removal again
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void PacketProcessorProcessPacketSessionPacketAfterFailedRemovalStartsNoAttempt()
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = new FailingRemovalPacketProcessor(appData, 1))
        {
            var sessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, SessionPacketSessionId);

            ProcessNetworkGameParticipants(packetProcessor, SessionPacketSessionId);

            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Session.packet", SessionPacketSessionId));

            Assert.AreEqual(1, packetProcessor.RemovalAttemptCount, "A session packet must start no removal attempt!");
            Assert.AreEqual(1, CountSessions(sessionDbId), "The session whose removal failed must still be stored!");
        }
    }

    /// <summary>
    /// A new session must try a due removal once more and be recorded whether that attempt succeeds or fails
    /// </summary>
    /// <param name="failureCount">Number of removal attempts that fail</param>
    /// <param name="previousSessionId">Unique session identifier of the session whose removal failed</param>
    /// <param name="nextSessionId">Unique session identifier of the next session</param>
    /// <param name="remainingSessions">Expected number of stored previous sessions</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow(1, RemovedPreviousSessionId, RemovedNextSessionId, 0)]
    [DataRow(2, KeptPreviousSessionId, KeptNextSessionId, 1)]
    public void PacketProcessorProcessPacketNewSessionAfterFailedRemovalRetriesAndRecordsNewSession(int failureCount, ulong previousSessionId, ulong nextSessionId, int remainingSessions)
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = new FailingRemovalPacketProcessor(appData, failureCount))
        {
            var previousSessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, previousSessionId);

            ProcessNetworkGameParticipants(packetProcessor, previousSessionId);

            var nextSessionDbId = PacketProcessorTestPackets.StartSession(packetProcessor, nextSessionId);

            Assert.AreEqual(2, packetProcessor.RemovalAttemptCount, "The new session must try the due removal exactly once more!");
            Assert.AreEqual(remainingSessions, CountSessions(previousSessionDbId), "Only a successful attempt must remove the previous session!");
            Assert.AreNotEqual(previousSessionDbId, nextSessionDbId, "The new session must be recorded as an own session!");
            Assert.AreEqual(nextSessionDbId, appData.LiveSessionId, "The new session must be the live session!");
            Assert.IsTrue(appData.IsLiveSession, "The new session must be live!");
        }
    }

    /// <summary>
    /// The session end event must not finish a session whose removal is due
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void PacketProcessorProcessPacketSessionEndAfterFailedRemovalDoesNotFinishSession()
    {
        AssertEndPacketDoesNotFinishSession(SessionEndSessionId, PacketProcessorTestPackets.GetSessionEndPacket(SessionEndSessionId));
    }

    /// <summary>
    /// A final classification must not finish a session whose removal is due
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void PacketProcessorProcessPacketFinalClassificationAfterFailedRemovalDoesNotFinishSession()
    {
        AssertEndPacketDoesNotFinishSession(FinalClassificationSessionId,
                                            PacketProcessorTestPackets.GetPacketData("F1-2025-FinalClassification.packet", FinalClassificationSessionId));
    }

    #endregion // Methods
}