using F1Server.Core.Data;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Runtime;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Tests of the invalid session handling of the packet processor
/// </summary>
[TestClass]
public class PacketProcessorInvalidSessionTests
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
    /// Unique session identifier used by these tests to work on an own database session
    /// </summary>
    private const ulong TestSessionId = 4915491549154915;

    /// <summary>
    /// Unique session identifier of the test checking the session list version, so every test works on an own session
    /// </summary>
    private const ulong SessionListTestSessionId = 4915491549154917;

    /// <summary>
    /// Unique session identifier of the test checking the live session data, so every test works on an own session
    /// </summary>
    private const ulong LiveSessionTestSessionId = 4915491549154918;

    /// <summary>
    /// Unique session identifier of the test checking that the data of the removed session is removed too
    /// </summary>
    private const ulong DependantsTestSessionId = 4915491549154960;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Starts a recorded session and checks that it was stored and published as live session
    /// </summary>
    /// <param name="packetProcessor">Packet processor receiving the packets</param>
    /// <param name="sessionId">Unique session identifier of the started session</param>
    /// <returns>Database id of the started session</returns>
    private static long StartSession(PacketProcessor packetProcessor, ulong sessionId)
    {
        var isProcessed = packetProcessor.ProcessPacket(GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", sessionId));

        Assert.IsTrue(isProcessed, "Session start event not correctly processed!");

        isProcessed = packetProcessor.ProcessPacket(GetPacketData("F1-2025-MelbourneRace-SessionFirst.packet", sessionId));

        Assert.IsTrue(isProcessed, "Session packet not correctly processed!");
        Assert.IsNotNull(packetProcessor.Session, "No session runtime data after the session packet!");
        Assert.AreNotEqual(0, packetProcessor.Session.SessionDbId, "Session was not stored in the database!");

        return packetProcessor.Session.SessionDbId;
    }

    /// <summary>
    /// Processes a participants packet of an online session, which marks the running session as invalid
    /// </summary>
    /// <param name="packetProcessor">Packet processor receiving the packet</param>
    /// <param name="sessionId">Unique session identifier of the running session</param>
    private static void ProcessNetworkGameParticipants(PacketProcessor packetProcessor, ulong sessionId)
    {
        // A participant of team 41 marks the session as an online session, which has to be removed again
        packetProcessor.ProcessPacket(GetPacketData("F1-2025-Participants.packet", sessionId, raw => raw[FirstParticipantTeamIdOffset] = NetworkGameTeamId));
    }

    /// <summary>
    /// Adds a lap with telemetry, a final classification and session attributes to the session of a participant
    /// </summary>
    /// <param name="sessionDbId">Database id of the session</param>
    /// <returns>Database id of the added lap</returns>
    private static long AddSessionDependants(long sessionDbId)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var participantId = dbFactory.GetRepository<ParticipantRepository>()?.GetQuery()?.Where(p => p.SessionId == sessionDbId).Select(p => p.Id).FirstOrDefault() ?? 0;

            Assert.AreNotEqual(0, participantId, "The participants packet must store participants!");

            var lap = new LapEntity
                      {
                          SessionId = sessionDbId,
                          ParticipantId = participantId,
                          LapNumber = 1
                      };

            var lapRepository = dbFactory.GetRepository<LapRepository>();
            var telemetryRepository = dbFactory.GetRepository<CarTelemetryRepository>();
            var classificationRepository = dbFactory.GetRepository<FinalClassificationRepository>();
            var attributesRepository = dbFactory.GetRepository<SessionAttributesRepository>();

            Assert.IsNotNull(lapRepository, "Lap repository should be resolvable!");
            Assert.IsNotNull(telemetryRepository, "Car telemetry repository should be resolvable!");
            Assert.IsNotNull(classificationRepository, "Final classification repository should be resolvable!");
            Assert.IsNotNull(attributesRepository, "Session attributes repository should be resolvable!");

            Assert.IsTrue(lapRepository.Add(lap), "Adding the lap should succeed!");
            Assert.IsTrue(telemetryRepository.Add(new CarTelemetryEntity
                                                  {
                                                      LapNumberId = lap.Id,
                                                      PacketNumber = 1
                                                  }),
                          "Adding the telemetry should succeed!");
            Assert.IsTrue(classificationRepository.Add(new FinalClassificationEntity
                                                       {
                                                           SessionId = sessionDbId,
                                                           ParticipantId = participantId
                                                       }),
                          "Adding the final classification should succeed!");

            if (attributesRepository.GetQuery()?.Any(a => a.SessionId == sessionDbId) != true)
            {
                Assert.IsTrue(attributesRepository.Add(new SessionAttributesEntity
                                                       {
                                                           SessionId = sessionDbId
                                                       }),
                              "Adding the session attributes should succeed!");
            }

            return lap.Id;
        }
    }

    /// <summary>
    /// Reads a sample packet file and replaces its unique session identifier
    /// </summary>
    /// <param name="fileName">Name of the sample packet file</param>
    /// <param name="sessionId">Unique session identifier the packet gets</param>
    /// <param name="modifyRawData">Optional modification of the raw packet data</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData GetPacketData(string fileName, ulong sessionId, Action<byte[]>? modifyRawData = null)
    {
        return PacketProcessorTestPackets.GetPacketData(fileName, sessionId, modifyRawData);
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Removing an invalid session must clear the runtime session without reporting a packet processing error
    /// </summary>
    [TestMethod]
    public void PacketProcessorProcessPacketInvalidSessionRemovesSessionWithoutError()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            var sessionDbId = StartSession(packetProcessor, TestSessionId);

            ProcessNetworkGameParticipants(packetProcessor, TestSessionId);

            Assert.IsNull(packetProcessor.Session, "Session runtime data was not cleared after the invalid session was removed!");
            Assert.IsTrue(string.IsNullOrWhiteSpace(packetProcessor.LastError), $"Removing an invalid session must not report an error: {packetProcessor.LastError}");

            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                var dbSessionData = dbFactory.GetRepository<SessionRepository>()?.GetQuery()?.FirstOrDefault(s => s.Id == sessionDbId);

                Assert.IsNull(dbSessionData, "Invalid session was not removed from the database!");
            }
        }
    }

    /// <summary>
    /// Removing an invalid session must remove its telemetry, laps, final classifications, participants and
    /// attributes together with the session
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void PacketProcessorProcessPacketNetworkGameRemovesSessionDependants()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            var sessionDbId = StartSession(packetProcessor, DependantsTestSessionId);

            Assert.IsTrue(packetProcessor.ProcessPacket(GetPacketData("F1-2025-Participants.packet", DependantsTestSessionId)), "Participants packet not correctly processed!");

            var lapId = AddSessionDependants(sessionDbId);

            ProcessNetworkGameParticipants(packetProcessor, DependantsTestSessionId);

            Assert.IsNull(packetProcessor.Session, "Session runtime data was not cleared after the invalid session was removed!");
            Assert.IsTrue(string.IsNullOrWhiteSpace(packetProcessor.LastError), $"Removing an invalid session must not report an error: {packetProcessor.LastError}");

            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                Assert.AreEqual(0, dbFactory.GetRepository<CarTelemetryRepository>()?.GetQuery()?.Count(t => t.LapNumberId == lapId), "The telemetry of the removed session must be removed!");
                Assert.AreEqual(0, dbFactory.GetRepository<LapRepository>()?.GetQuery()?.Count(l => l.SessionId == sessionDbId), "The laps of the removed session must be removed!");
                Assert.AreEqual(0, dbFactory.GetRepository<FinalClassificationRepository>()?.GetQuery()?.Count(f => f.SessionId == sessionDbId), "The final classifications of the removed session must be removed!");
                Assert.AreEqual(0, dbFactory.GetRepository<ParticipantRepository>()?.GetQuery()?.Count(p => p.SessionId == sessionDbId), "The participants of the removed session must be removed!");
                Assert.AreEqual(0, dbFactory.GetRepository<SessionAttributesRepository>()?.GetQuery()?.Count(a => a.SessionId == sessionDbId), "The attributes of the removed session must be removed!");
                Assert.AreEqual(0, dbFactory.GetRepository<SessionRepository>()?.GetQuery()?.Count(s => s.Id == sessionDbId), "The removed session must be removed from the database!");
            }
        }
    }

    /// <summary>
    /// Removing an invalid session must increment the session list version
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void PacketProcessorProcessPacketInvalidSessionInvalidatesSessionList()
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(appData))
        {
            StartSession(packetProcessor, SessionListTestSessionId);

            var versionBeforeRemoval = appData.SessionListVersion;

            ProcessNetworkGameParticipants(packetProcessor, SessionListTestSessionId);

            Assert.IsNull(packetProcessor.Session, "Session runtime data was not cleared after the invalid session was removed!");
            Assert.AreEqual(versionBeforeRemoval + 1, appData.SessionListVersion, "Removing an invalid session must increment the session list version once!");
        }
    }

    /// <summary>
    /// Removing an invalid session must clear the live session id and data together
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketProcessorProcessPacketInvalidSessionClearsLiveSessionData()
    {
        var appData = new F1ServerApplicationData();

        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(appData))
        {
            StartSession(packetProcessor, LiveSessionTestSessionId);

            Assert.AreNotEqual(0, appData.LiveSessionId, "The started session must be the live session!");
            Assert.IsNotNull(appData.LiveSessionData, "The started session must provide live session data!");

            ProcessNetworkGameParticipants(packetProcessor, LiveSessionTestSessionId);

            Assert.AreEqual(0, appData.LiveSessionId, "The live session id must be cleared with the invalid session!");
            Assert.IsNull(appData.LiveSessionData, "The live session data of the removed invalid session must be cleared!");
        }
    }

    #endregion // Methods
}