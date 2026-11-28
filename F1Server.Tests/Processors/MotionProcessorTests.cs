using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Service.Processors;
using F1Server.Service.Runtime;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;

namespace F1Server.Tests.Processors;

/// <summary>
/// Class to test the motion processor class, which learns the track shape together with the lap data processor
/// </summary>
[TestClass]
public class MotionProcessorTests
{
    #region Constants

    /// <summary>
    /// Database id of the test session
    /// </summary>
    private const long SessionDbId = 460100;

    /// <summary>
    /// Length of the synthetic circular track in meters
    /// </summary>
    private const int TrackLength = 800;

    /// <summary>
    /// Database id of the game version used by the tests
    /// </summary>
    private const long GameVersionDbId = 930001;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a recordable session runtime data object with a track shape recorder
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="trackDbId">Database id of the recorded track</param>
    /// <returns>Session runtime data</returns>
    private static SessionRuntimeData CreateSessionRuntimeData(int gameVersion, long trackDbId)
    {
        return new SessionRuntimeData(gameVersion, (ulong)SessionDbId, SessionType.Practice1)
               {
                   IsRecordable = true,
                   SessionDbId = SessionDbId,
                   CurrentSession = new LiveSessionData
                                    {
                                        DbId = SessionDbId,
                                        SessionGameId = (ulong)SessionDbId,
                                        SessionType = SessionType.Practice1
                                    },
                   IsTrackShapeChecked = true,
                   TrackShapeRecorder = new TrackShapeRecorder(trackDbId, TrackLength)
               };
    }

    /// <summary>
    /// Creates a packet header of the given game version, packet type and frame
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="packetType">Packet type</param>
    /// <param name="frameIdentifier">Frame identifier</param>
    /// <returns>Packet header</returns>
    private static PacketHeader CreatePacketHeader(int gameVersion, PacketTypes packetType, uint frameIdentifier)
    {
        return new PacketHeader
               {
                   GameVersion = (ushort)gameVersion,
                   PacketType = packetType,
                   UniqueSessionId = (ulong)SessionDbId,
                   FrameIdentifier = frameIdentifier
               };
    }

    /// <summary>
    /// Creates the runtime game information used by the tested processors
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <returns>Runtime game information</returns>
    private static LiveGameData CreateGameInfo(int gameVersion)
    {
        return new LiveGameData
               {
                   DbId = GameVersionDbId,
                   GameVersion = gameVersion
               };
    }

    /// <summary>
    /// Creates the motion packet of a frame with the first car on a circular track at the given lap distance
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="frameIdentifier">Frame identifier</param>
    /// <param name="lapDistance">Lap distance in meters</param>
    /// <returns>Motion packet</returns>
    private static MotionData CreateMotionPacket(int gameVersion, uint frameIdentifier, float lapDistance)
    {
        var motion = TrackShapeTestData.CreateMotion(gameVersion);
        var radius = TrackLength / (2 * Math.PI);
        var angle = 2 * Math.PI * lapDistance / TrackLength;

        motion.CarMotionData[0].WorldPositionX = (float)(radius * Math.Cos(angle));
        motion.CarMotionData[0].WorldPositionZ = (float)(radius * Math.Sin(angle));

        return new MotionData(CreatePacketHeader(gameVersion, PacketTypes.Motion, frameIdentifier), motion);
    }

    /// <summary>
    /// Creates the lap data packet of a frame with the first car on a flying lap at the given lap distance
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="frameIdentifier">Frame identifier</param>
    /// <param name="lapDistance">Lap distance in meters</param>
    /// <returns>Lap data packet</returns>
    private static LapData CreateLapDataPacket(int gameVersion, uint frameIdentifier, float lapDistance)
    {
        var lapData = TrackShapeTestData.CreateEmptyLapData(gameVersion);

        lapData.LapData[0] = TrackShapeTestData.CreateCarLapData(gameVersion, lapDistance, PitStatus.None, DriverStatus.FlyingLap, ResultStatus.Active);

        return new LapData(CreatePacketHeader(gameVersion, PacketTypes.LapData, frameIdentifier), lapData);
    }

    /// <summary>
    /// Drives one lap on the circular track, every frame sends the motion packet first and the lap data packet afterwards like the game
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="sessionRuntimeData">Session runtime data</param>
    /// <param name="step">Driven distance between two frames in meters</param>
    private static void DriveLap(int gameVersion, SessionRuntimeData sessionRuntimeData, float step)
    {
        var gameInfo = CreateGameInfo(gameVersion);
        var motionProcessor = new MotionProcessor(TestData.ServiceProvider, CreatePacketHeader(gameVersion, PacketTypes.Motion, 0), gameInfo);
        var lapDataProcessor = new LapDataProcessor(TestData.ServiceProvider, CreatePacketHeader(gameVersion, PacketTypes.LapData, 0), gameInfo);
        var frameIdentifier = 1u;

        // The shape is ready after crossing the start/finish line and stored with the motion packet of the following frame
        for (var lapDistance = 0f; lapDistance < TrackLength + (2 * step); lapDistance += step)
        {
            var currentLapDistance = lapDistance % TrackLength;

            Assert.IsTrue(motionProcessor.Process(CreateMotionPacket(gameVersion, frameIdentifier, currentLapDistance), sessionRuntimeData), "Motion packet was not processed!");
            Assert.IsTrue(lapDataProcessor.Process(CreateLapDataPacket(gameVersion, frameIdentifier, currentLapDistance), sessionRuntimeData), "Lap data packet was not processed!");

            frameIdentifier++;
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that one driven lap of motion and lap data packets is learned and stored as track shape
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="trackDbId">Database id of the recorded track</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [DataRow(2021, 940021L)]
    [DataRow(2022, 940022L)]
    [DataRow(2023, 940023L)]
    [DataRow(2024, 940024L)]
    [DataRow(2025, 940025L)]
    [DataRow(2026, 940026L)]
    public async Task MotionProcessorProcessDrivenLapStoresTrackShapeAsync(int gameVersion, long trackDbId)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, trackDbId);

        DriveLap(gameVersion, sessionRuntimeData, 3f);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        Assert.IsTrue(sessionRuntimeData.TrackShapeRecorder?.IsFinished, $"F1 {gameVersion}: The recording must be finished after storing the shape!");
        Assert.IsNotNull(points, $"F1 {gameVersion}: The driven lap must be stored as track shape!");
        Assert.HasCount(TrackLength / 5, points, $"F1 {gameVersion}: The track shape must contain one point every 5 meters!");
        Assert.AreEqual(TrackLength / (2 * Math.PI), points[0].PositionX, 0.5, $"F1 {gameVersion}: The first point must lie on the start/finish line!");
    }

    /// <summary>
    /// Verifies that half a lap is not stored and the recording continues
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2026)]
    public void MotionProcessorProcessIncompleteLapKeepsRecording(int gameVersion)
    {
        const long trackDbId = 940100;

        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, trackDbId);
        var processor = new MotionProcessor(TestData.ServiceProvider, CreatePacketHeader(gameVersion, PacketTypes.Motion, 0), CreateGameInfo(gameVersion));

        sessionRuntimeData.TrackShapeRecorder?.AddLapData(1, CreateLapDataPacket(gameVersion, 1, 100f).PacketData!);

        var isProcessed = processor.Process(CreateMotionPacket(gameVersion, 1, 100f), sessionRuntimeData);

        Assert.IsTrue(isProcessed, $"F1 {gameVersion}: Motion packet was not processed!");
        Assert.AreEqual(1, sessionRuntimeData.TrackShapeRecorder?.Builder.SampleCount, $"F1 {gameVersion}: The position must be recorded!");
        Assert.IsFalse(sessionRuntimeData.TrackShapeRecorder?.IsFinished, $"F1 {gameVersion}: An incomplete recording must continue!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsFalse(TrackShapeStorage.ExistsShape(dbFactory, trackDbId, GameVersionDbId), $"F1 {gameVersion}: An incomplete recording must not be stored!");
        }
    }

    /// <summary>
    /// Verifies that undecoded motion packets of games before F1 2021 are accepted without recording a position
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2019)]
    [DataRow(2020)]
    public void MotionProcessorProcessUnknownDataReturnsTrue(int gameVersion)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, 940200);
        var packetHeader = CreatePacketHeader(gameVersion, PacketTypes.Motion, 1);
        var processor = new MotionProcessor(TestData.ServiceProvider, packetHeader, CreateGameInfo(gameVersion));

        var isProcessed = processor.Process(new UnknownData(packetHeader), sessionRuntimeData);

        Assert.IsTrue(isProcessed, $"F1 {gameVersion}: An undecoded motion packet must not be reported as error!");
        Assert.AreEqual(0, sessionRuntimeData.TrackShapeRecorder?.Builder.SampleCount, $"F1 {gameVersion}: An undecoded motion packet must not record a position!");
    }

    /// <summary>
    /// Verifies that a session without track shape recorder, e.g. because the shape is already known, is processed without error
    /// </summary>
    [TestMethod]
    public void MotionProcessorProcessWithoutRecorderReturnsTrue()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, 940300);

        sessionRuntimeData.TrackShapeRecorder = null;

        var processor = new MotionProcessor(TestData.ServiceProvider, CreatePacketHeader(2025, PacketTypes.Motion, 0), CreateGameInfo(2025));

        var isProcessed = processor.Process(CreateMotionPacket(2025, 1, 100f), sessionRuntimeData);

        Assert.IsTrue(isProcessed, "A motion packet without recorder must be processed without error!");
        Assert.IsTrue(string.IsNullOrEmpty(processor.LastException), "A motion packet without recorder must not produce an error!");
    }

    #endregion // Methods
}