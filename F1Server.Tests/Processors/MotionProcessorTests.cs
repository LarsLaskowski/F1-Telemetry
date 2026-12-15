using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Service.Processors;
using F1Server.Service.Runtime;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;
using F1Server.Tests.Runtime;

using Microsoft.Extensions.DependencyInjection;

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

    #region Fields

    /// <summary>
    /// Gate currently holding the database writer, released by <see cref="ReleaseGate"/> if a test did not finish
    /// </summary>
    private GatedJob? _openGate;

    #endregion // Fields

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
    /// Drives laps on the circular track, every frame sends the motion packet first and the lap data packet afterwards
    /// like the game, the car crosses the start/finish line once per lap and drives two more frames afterwards
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="sessionRuntimeData">Session runtime data</param>
    /// <param name="step">Driven distance between two frames in meters</param>
    /// <param name="laps">Number of driven laps</param>
    private static void DriveLaps(int gameVersion, SessionRuntimeData sessionRuntimeData, float step, int laps)
    {
        var gameInfo = CreateGameInfo(gameVersion);
        var motionProcessor = new MotionProcessor(TestData.ServiceProvider, CreatePacketHeader(gameVersion, PacketTypes.Motion, 0), gameInfo);
        var lapDataProcessor = new LapDataProcessor(TestData.ServiceProvider, CreatePacketHeader(gameVersion, PacketTypes.LapData, 0), gameInfo);
        var frameIdentifier = 1u;

        // The shape is ready after a crossing of the start/finish line and stored with the motion packet of the following frame
        for (var lapDistance = 0f; lapDistance < (laps * TrackLength) + (2 * step); lapDistance += step)
        {
            var currentLapDistance = lapDistance % TrackLength;

            Assert.IsTrue(motionProcessor.Process(CreateMotionPacket(gameVersion, frameIdentifier, currentLapDistance), sessionRuntimeData), "Motion packet was not processed!");
            Assert.IsTrue(lapDataProcessor.Process(CreateLapDataPacket(gameVersion, frameIdentifier, currentLapDistance), sessionRuntimeData), "Lap data packet was not processed!");

            frameIdentifier++;
        }
    }

    /// <summary>
    /// Creates a service provider with its own application data, so the published live positions of a test are not
    /// overwritten by other tests
    /// </summary>
    /// <param name="appData">Application data of the service provider</param>
    /// <returns>Service provider</returns>
    private static ServiceProvider CreateServiceProvider(F1ServerApplicationData appData)
    {
        var services = new ServiceCollection();

        services.AddSingleton(appData);

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Sends the motion packets of one second at 60 Hz and counts the published snapshots of the live positions
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="sessionRuntimeData">Session runtime data</param>
    /// <param name="appData">Application data receiving the snapshots</param>
    /// <returns>Number of published snapshots</returns>
    private static int SendOneSecondOfMotionPackets(int gameVersion, SessionRuntimeData sessionRuntimeData, F1ServerApplicationData appData)
    {
        using (var serviceProvider = CreateServiceProvider(appData))
        {
            var processor = new MotionProcessor(serviceProvider, CreatePacketHeader(gameVersion, PacketTypes.Motion, 0), CreateGameInfo(gameVersion));
            var snapshots = new HashSet<LivePositionsData>(ReferenceEqualityComparer.Instance);

            foreach (var frame in Enumerable.Range(1, 60))
            {
                var motionPacket = CreateMotionPacket(gameVersion, (uint)frame, frame * 10f);

                motionPacket.PacketHeader.SessionTime = 300f + (frame / 60f);

                Assert.IsTrue(processor.Process(motionPacket, sessionRuntimeData), $"F1 {gameVersion}: Motion packet was not processed!");

                if (appData.LivePositions is not null)
                {
                    snapshots.Add(appData.LivePositions);
                }
            }

            return snapshots.Count;
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Releases a gate a timed-out test left behind, so the shared database writer cannot stay blocked
    /// </summary>
    [TestCleanup]
    public void ReleaseGate()
    {
        _openGate?.Release();
        _openGate = null;
    }

    /// <summary>
    /// Verifies that the motion packets of a valid session are published as live positions about 10 times per second
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void MotionProcessorProcessValidSessionPublishesLivePositions(int gameVersion)
    {
        var appData = new F1ServerApplicationData();
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, 940400);

        sessionRuntimeData.TrackShapeRecorder = null;
        sessionRuntimeData.TrackDbId = 940400;
        sessionRuntimeData.Participants[0] = new ParticipantRuntimeData(sessionRuntimeData)
                                             {
                                                 ArrayIndex = 0,
                                                 DriverName = "Test Driver",
                                                 TeamName = "Test Team"
                                             };

        var snapshots = SendOneSecondOfMotionPackets(gameVersion, sessionRuntimeData, appData);

        Assert.AreEqual(10, snapshots, $"F1 {gameVersion}: One second at 60 Hz must be published 10 times!");
        Assert.IsNotNull(appData.LivePositions, $"F1 {gameVersion}: The latest snapshot must be available!");
        Assert.AreEqual(SessionDbId, appData.LivePositions.SessionDbId, $"F1 {gameVersion}: The snapshot must belong to the session!");
        Assert.AreEqual(940400L, appData.LivePositions.TrackDbId, $"F1 {gameVersion}: The snapshot must name the track!");
        Assert.AreEqual(GameVersionDbId, appData.LivePositions.GameVersionDbId, $"F1 {gameVersion}: The snapshot must name the game version!");
        Assert.HasCount(1, appData.LivePositions.Cars, $"F1 {gameVersion}: The participant must be sent!");
        Assert.AreEqual("Test Driver", appData.LivePositions.Cars[0].DriverName, $"F1 {gameVersion}: The driver must be named!");
        Assert.AreEqual("Test Team", appData.LivePositions.Cars[0].TeamName, $"F1 {gameVersion}: The team must be named!");
    }

    /// <summary>
    /// Verifies that the motion packets of a session that is not recorded are not published
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2026)]
    public void MotionProcessorProcessInvalidSessionPublishesNoLivePositions(int gameVersion)
    {
        var appData = new F1ServerApplicationData();
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, 940500);

        sessionRuntimeData.TrackShapeRecorder = null;
        sessionRuntimeData.IsRecordable = false;

        var snapshots = SendOneSecondOfMotionPackets(gameVersion, sessionRuntimeData, appData);

        Assert.AreEqual(0, snapshots, $"F1 {gameVersion}: A session that is not recorded must not be published!");
        Assert.IsNull(appData.LivePositions, $"F1 {gameVersion}: No snapshot must be available!");
    }

    /// <summary>
    /// Verifies that three driven laps of motion and lap data packets are learned and stored as track shape at the
    /// crossing that completes the second lap, the first crossing of the car completes no lap
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="trackDbId">Database id of the recorded track</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC8")]
    [DataRow(2021, 940021L)]
    [DataRow(2022, 940022L)]
    [DataRow(2023, 940023L)]
    [DataRow(2024, 940024L)]
    [DataRow(2025, 940025L)]
    [DataRow(2026, 940026L)]
    public async Task MotionProcessorProcessThreeLapsStoresTrackShapeAsync(int gameVersion, long trackDbId)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, trackDbId);

        DriveLaps(gameVersion, sessionRuntimeData, 3f, 3);

        await DatabaseWriter.FlushAsync().ConfigureAwait(false);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        Assert.IsTrue(sessionRuntimeData.TrackShapeRecorder?.IsFinished, $"F1 {gameVersion}: The recording must be finished after storing the shape!");
        Assert.AreEqual(TrackShapeRecorder.MinCompletedLaps, sessionRuntimeData.TrackShapeRecorder?.CompletedLaps, $"F1 {gameVersion}: The shape must be stored at the crossing that completes the second lap!");
        Assert.IsNotNull(points, $"F1 {gameVersion}: The driven laps must be stored as track shape!");
        Assert.HasCount(TrackLength / 5, points, $"F1 {gameVersion}: The track shape must contain one point every 5 meters!");
        Assert.AreEqual(TrackLength / (2 * Math.PI), points[0].PositionX, 0.5, $"F1 {gameVersion}: The first point must lie on the start/finish line!");
    }

    /// <summary>
    /// Verifies that a ready shape is handed to the database writer without a database call: while the writer is held,
    /// the recording is finished, takes no further positions and no shape exists, and once the writer ran, exactly that
    /// shape is stored
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC1")]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task MotionProcessorProcessReadyShapeEnqueuesStoreWithoutDatabaseCallAsync()
    {
        const int gameVersion = 2025;
        const long trackDbId = 940200;

        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, trackDbId);
        var recorder = sessionRuntimeData.TrackShapeRecorder;
        var gate = new GatedJob();

        _openGate = gate;

        try
        {
            DatabaseWriter.Enqueue(gate);

            DriveLaps(gameVersion, sessionRuntimeData, 3f, 3);

            var sampleCount = recorder?.Builder.SampleCount;
            var processor = new MotionProcessor(TestData.ServiceProvider, CreatePacketHeader(gameVersion, PacketTypes.Motion, 0), CreateGameInfo(gameVersion));

            Assert.IsTrue(processor.Process(CreateMotionPacket(gameVersion, 1000, 123f), sessionRuntimeData), "Motion packet was not processed!");
            Assert.IsTrue(new LapDataProcessor(TestData.ServiceProvider, CreatePacketHeader(gameVersion, PacketTypes.LapData, 0), CreateGameInfo(gameVersion)).Process(CreateLapDataPacket(gameVersion, 1000, 123f), sessionRuntimeData), "Lap data packet was not processed!");

            Assert.IsTrue(recorder?.IsFinished, "The recording must be finished when the shape is handed to the writer!");
            Assert.AreEqual(sampleCount, recorder?.Builder.SampleCount, "A finished recording must take no further positions!");

            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                Assert.IsFalse(TrackShapeStorage.ExistsShape(dbFactory, trackDbId, GameVersionDbId), "The shape must not be stored on the packet thread!");
            }
        }
        finally
        {
            gate.Release();
        }

        await DatabaseWriter.FlushAsync().ConfigureAwait(false);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        Assert.IsNotNull(points, "The shape must be stored once the writer ran!");
        Assert.HasCount(TrackLength / 5, points, "The track shape must contain one point every 5 meters!");
    }

    /// <summary>
    /// Verifies that one driven lap of one car is not stored, although it covers the whole track, and the recording continues
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="trackDbId">Database id of the recorded track</param>
    [TestMethod]
    [TestCategory("AC8")]
    [DataRow(2021, 940031L)]
    [DataRow(2022, 940032L)]
    [DataRow(2023, 940033L)]
    [DataRow(2024, 940034L)]
    [DataRow(2025, 940035L)]
    [DataRow(2026, 940036L)]
    public void MotionProcessorProcessOneLapStoresNoTrackShape(int gameVersion, long trackDbId)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, trackDbId);

        DriveLaps(gameVersion, sessionRuntimeData, 3f, 1);

        DatabaseWriter.Flush();

        Assert.IsTrue(sessionRuntimeData.TrackShapeRecorder?.Builder.IsComplete, $"F1 {gameVersion}: The driven lap must cover the whole track!");
        Assert.IsFalse(sessionRuntimeData.TrackShapeRecorder?.IsFinished, $"F1 {gameVersion}: The recording must continue after one lap!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsFalse(TrackShapeStorage.ExistsShape(dbFactory, trackDbId, GameVersionDbId), $"F1 {gameVersion}: One lap of one car must not be stored!");
        }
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

        DatabaseWriter.Flush();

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