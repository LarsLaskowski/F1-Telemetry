using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Service.Runtime;
using F1Server.Tests.Data;

namespace F1Server.Tests.Service;

/// <summary>
/// Contains unit tests verifying that the <see cref="LivePositionsBuilder"/> creates the snapshots of the live positions
/// with driver and team for every game version with decoded motion packets (F1 2021 - F1 2026) and limits them to about 10 per second
/// </summary>
[TestClass]
public class LivePositionsBuilderTests
{
    #region Constants

    /// <summary>
    /// Database id of the test session
    /// </summary>
    private const long SessionDbId = 470100;

    /// <summary>
    /// Database id of the track of the test session
    /// </summary>
    private const long TrackDbId = 470200;

    /// <summary>
    /// Database id of the game version of the test session
    /// </summary>
    private const long GameVersionDbId = 470300;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates the session runtime data with the participants of the first two cars of <see cref="TrackShapeTestData.CreateMotion"/>
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <returns>Session runtime data</returns>
    private static SessionRuntimeData CreateSessionRuntimeData(int gameVersion)
    {
        var sessionRuntimeData = new SessionRuntimeData(gameVersion, (ulong)SessionDbId, SessionType.Race)
                                 {
                                     SessionDbId = SessionDbId,
                                     TrackDbId = TrackDbId
                                 };

        sessionRuntimeData.Participants[1] = new ParticipantRuntimeData(sessionRuntimeData)
                                             {
                                                 ArrayIndex = 1,
                                                 DriverName = "Second Driver",
                                                 TeamName = "Second Team",
                                                 CarNumber = 44,
                                                 CurrentStatus = DriverStatus.InGarage
                                             };
        sessionRuntimeData.Participants[0] = new ParticipantRuntimeData(sessionRuntimeData)
                                             {
                                                 ArrayIndex = 0,
                                                 DriverName = "First Driver",
                                                 TeamName = "First Team",
                                                 CarNumber = 1,
                                                 CurrentStatus = DriverStatus.FlyingLap,
                                                 LiveData = new LiveDriverData
                                                            {
                                                                CarPosition = 3
                                                            }
                                             };

        return sessionRuntimeData;
    }

    /// <summary>
    /// Creates a motion packet of the given game version
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="sessionTime">Session time in seconds</param>
    /// <returns>Motion packet</returns>
    private static MotionData CreateMotionPacket(int gameVersion, float sessionTime)
    {
        var header = new PacketHeader
                     {
                         GameVersion = (ushort)gameVersion,
                         PacketType = PacketTypes.Motion,
                         UniqueSessionId = (ulong)SessionDbId,
                         SessionTime = sessionTime,
                         FrameIdentifier = 4711,
                         PlayerCarIndex = 1
                     };

        return new MotionData(header, TrackShapeTestData.CreateMotion(gameVersion));
    }

    /// <summary>
    /// Replays one second of motion packets at the given rate and counts the snapshots that are due
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="packetsPerSecond">Rate of the motion packets in Hz</param>
    /// <returns>Number of snapshots created during the second</returns>
    private static int CountSnapshots(int gameVersion, int packetsPerSecond)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion);
        var snapshots = 0;

        foreach (var frame in Enumerable.Range(0, packetsPerSecond))
        {
            var sessionTime = 100f + ((float)frame / packetsPerSecond);

            if (LivePositionsBuilder.IsDue(sessionRuntimeData, sessionTime))
            {
                LivePositionsBuilder.Create(CreateMotionPacket(gameVersion, sessionTime), sessionRuntimeData, GameVersionDbId);

                snapshots++;
            }
        }

        return snapshots;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that the snapshot contains every participant with driver, team and world position, ordered by the car index
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void LivePositionsBuilderCreateReturnsParticipantsWithPositions(int gameVersion)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion);

        var snapshot = LivePositionsBuilder.Create(CreateMotionPacket(gameVersion, 12.5f), sessionRuntimeData, GameVersionDbId);

        Assert.AreEqual(SessionDbId, snapshot.SessionDbId, $"F1 {gameVersion}: The session must be named!");
        Assert.AreEqual(TrackDbId, snapshot.TrackDbId, $"F1 {gameVersion}: The track must be named to load its shape!");
        Assert.AreEqual(GameVersionDbId, snapshot.GameVersionDbId, $"F1 {gameVersion}: The game version must be named to load the track shape!");
        Assert.AreEqual(4711u, snapshot.FrameIdentifier, $"F1 {gameVersion}: The frame of the motion packet must be named!");
        Assert.HasCount(2, snapshot.Cars, $"F1 {gameVersion}: Only the cars with participant data must be sent!");

        var first = snapshot.Cars[0];
        var second = snapshot.Cars[1];

        Assert.AreEqual(0, first.ArrayIndex, $"F1 {gameVersion}: The cars must be ordered by their index!");
        Assert.AreEqual("First Driver", first.DriverName, $"F1 {gameVersion}: The driver must be named!");
        Assert.AreEqual("First Team", first.TeamName, $"F1 {gameVersion}: The team must be named!");
        Assert.AreEqual(1, first.CarNumber, $"F1 {gameVersion}: The car number must be sent!");
        Assert.AreEqual(3, first.CarPosition, $"F1 {gameVersion}: The position in the session must be taken from the live data!");
        Assert.AreEqual(DriverStatus.FlyingLap, first.DriverStatus, $"F1 {gameVersion}: The driver status must be sent!");
        Assert.IsFalse(first.IsPlayer, $"F1 {gameVersion}: The first car is not the car of the player!");
        Assert.AreEqual(100f, first.PositionX, 0.001f, $"F1 {gameVersion}: The world position X must be sent!");
        Assert.AreEqual(-200f, first.PositionZ, 0.001f, $"F1 {gameVersion}: The world position Z must be sent!");
        Assert.AreEqual("Second Driver", second.DriverName, $"F1 {gameVersion}: The second driver must be named!");
        Assert.AreEqual(0, second.CarPosition, $"F1 {gameVersion}: A car without live data has no position yet!");
        Assert.IsTrue(second.IsPlayer, $"F1 {gameVersion}: The car of the player must be marked!");
        Assert.AreEqual(110f, second.PositionX, 0.001f, $"F1 {gameVersion}: The world position X of the second car must be sent!");
        Assert.AreEqual(-190f, second.PositionZ, 0.001f, $"F1 {gameVersion}: The world position Z of the second car must be sent!");
        Assert.AreEqual(12.5f, sessionRuntimeData.LastLivePositionsSessionTime, $"F1 {gameVersion}: The session time of the snapshot must be remembered!");
    }

    /// <summary>
    /// Verifies that a car with an invalid world position is not sent
    /// </summary>
    [TestMethod]
    public void LivePositionsBuilderCreateSkipsInvalidPosition()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025);
        var motionPacket = CreateMotionPacket(2025, 1f);

        motionPacket.PacketData!.CarMotionData[1].WorldPositionZ = float.NaN;

        var snapshot = LivePositionsBuilder.Create(motionPacket, sessionRuntimeData, GameVersionDbId);

        Assert.HasCount(1, snapshot.Cars, "A car with an invalid position must not be sent!");
        Assert.AreEqual(0, snapshot.Cars[0].ArrayIndex, "The car with a valid position must be sent!");
    }

    /// <summary>
    /// Verifies that the motion packets of one second at 60 Hz result in 10 snapshots
    /// </summary>
    [TestMethod]
    public void LivePositionsBuilderIsDueLimitsToTenPerSecond()
    {
        var snapshots = CountSnapshots(2026, 60);

        Assert.AreEqual(10, snapshots, "One second of motion packets at 60 Hz must result in 10 snapshots!");
    }

    /// <summary>
    /// Verifies that the snapshots follow a low packet rate of the game, every packet of a 20 Hz stream is due
    /// although the packets do not arrive at exact intervals
    /// </summary>
    [TestMethod]
    public void LivePositionsBuilderIsDueKeepsLowPacketRate()
    {
        var sessionRuntimeData = new SessionRuntimeData(2024, (ulong)SessionDbId, SessionType.Race)
                                 {
                                     LastLivePositionsSessionTime = 10f
                                 };

        var isDue = LivePositionsBuilder.IsDue(sessionRuntimeData, 10.095f);

        Assert.IsTrue(isDue, "A packet arriving slightly before the interval is over must be published!");
    }

    /// <summary>
    /// Verifies that a packet within the interval is not published
    /// </summary>
    [TestMethod]
    public void LivePositionsBuilderIsDueWithinIntervalReturnsFalse()
    {
        var sessionRuntimeData = new SessionRuntimeData(2023, (ulong)SessionDbId, SessionType.Race)
                                 {
                                     LastLivePositionsSessionTime = 10f
                                 };

        var isDue = LivePositionsBuilder.IsDue(sessionRuntimeData, 10.05f);

        Assert.IsFalse(isDue, "A packet within the interval must not be published!");
    }

    /// <summary>
    /// Verifies that the first packet of a session is published
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void LivePositionsBuilderIsDueFirstPacketReturnsTrue()
    {
        var sessionRuntimeData = new SessionRuntimeData(2022, (ulong)SessionDbId, SessionType.Race);

        var isFirstDue = LivePositionsBuilder.IsDue(sessionRuntimeData, 50f);

        Assert.IsTrue(isFirstDue, "The first packet must be published!");
    }

    /// <summary>
    /// Verifies that a packet after a flashback is published immediately
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void LivePositionsBuilderIsDueAfterFlashbackReturnsTrue()
    {
        var sessionRuntimeData = new SessionRuntimeData(2022, (ulong)SessionDbId, SessionType.Race)
                                 {
                                     LastLivePositionsSessionTime = 50f
                                 };

        var isFlashbackDue = LivePositionsBuilder.IsDue(sessionRuntimeData, 45f);

        Assert.IsTrue(isFlashbackDue, "A packet after a flashback must be published immediately!");
    }

    #endregion // Methods
}