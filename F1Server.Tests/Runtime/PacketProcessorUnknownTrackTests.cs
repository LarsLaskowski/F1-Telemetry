using F1Server.Core.Data;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Service.Runtime;
using F1Server.Tests.Data;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Tests of the handling of a session on a track that is not in the track list
/// </summary>
[TestClass]
public class PacketProcessorUnknownTrackTests
{
    #region Constants

    /// <summary>
    /// Offset of the track number inside a F1 2025 session packet
    /// </summary>
    private const int TrackNumberOffset = 36;

    /// <summary>
    /// Track number that is not in the track list
    /// </summary>
    private const byte UnknownTrackNumber = 99;

    /// <summary>
    /// Event name of the log message for a session that is not recorded because of an unknown track
    /// </summary>
    private const string UnknownTrackEventName = "UnknownTrackSessionNotRecorded";

    /// <summary>
    /// Unique session identifier of the test checking that no session is recorded
    /// </summary>
    private const ulong NoSessionTestSessionId = 4915491549154950;

    /// <summary>
    /// Unique session identifier of the test counting the warnings
    /// </summary>
    private const ulong WarningTestSessionId = 4915491549154951;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a session packet of a session on a track that is not in the track list
    /// </summary>
    /// <param name="sessionId">Unique session identifier the packet gets</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData GetUnknownTrackSessionPacket(ulong sessionId)
    {
        return PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-SessionFirst.packet", sessionId, raw => raw[TrackNumberOffset] = UnknownTrackNumber);
    }

    /// <summary>
    /// Creates application data with a recording logger
    /// </summary>
    /// <param name="logger">Logger recording the written log records</param>
    /// <returns>Application data using the logger</returns>
    private static F1ServerApplicationData CreateApplicationData(out RecordingLogger logger)
    {
        logger = new RecordingLogger();

        return new F1ServerApplicationData
               {
                   Logger = logger
               };
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// A recordable session on an unknown track must not be recorded
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void PacketProcessorProcessPacketUnknownTrackRecordsNoSession()
    {
        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(new F1ServerApplicationData()))
        {
            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", NoSessionTestSessionId));
            packetProcessor.ProcessPacket(GetUnknownTrackSessionPacket(NoSessionTestSessionId));

            Assert.IsNull(packetProcessor.Session, "A session on an unknown track must not provide runtime data!");

            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                var sessionCount = dbFactory.GetRepository<SessionRepository>()?.GetQuery()?.Count(s => s.SessionId == NoSessionTestSessionId);

                Assert.IsNotNull(sessionCount, "Session query should be resolvable!");
                Assert.AreEqual(0, sessionCount.Value, "A session on an unknown track must not be stored in the database!");
            }
        }
    }

    /// <summary>
    /// A session on an unknown track must be reported once, however many session packets arrive
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void PacketProcessorProcessPacketUnknownTrackWarnsOncePerSession()
    {
        var appData = CreateApplicationData(out var logger);

        using (var packetProcessor = PacketProcessorTestPackets.CreatePacketProcessor(appData))
        {
            packetProcessor.ProcessPacket(PacketProcessorTestPackets.GetPacketData("F1-2025-MelbourneRace-Event-SessionStart.packet", WarningTestSessionId));

            for (var packetIndex = 0; packetIndex < 3; packetIndex++)
            {
                packetProcessor.ProcessPacket(GetUnknownTrackSessionPacket(WarningTestSessionId));
            }

            var warningCount = logger.EventNames.Count(e => e == UnknownTrackEventName);

            Assert.AreEqual(1, warningCount, "The unknown track must be logged once per session, not once per session packet!");
        }
    }

    #endregion // Methods
}