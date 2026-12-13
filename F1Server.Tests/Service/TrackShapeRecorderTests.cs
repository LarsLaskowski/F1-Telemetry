using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Interfaces;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;

namespace F1Server.Tests.Service;

/// <summary>
/// Contains unit tests verifying that the <see cref="TrackShapeRecorder"/> pairs the motion and lap data packets of
/// the same frame for every game version with decoded motion packets (F1 2021 - F1 2026) and only takes over the
/// positions of active cars on the race track
/// </summary>
[TestClass]
public class TrackShapeRecorderTests
{
    #region Constants

    /// <summary>
    /// Database id of the recorded track
    /// </summary>
    private const long TrackDbId = 9001;

    /// <summary>
    /// Length of the recorded track in meters
    /// </summary>
    private const int TrackLength = 5000;

    /// <summary>
    /// Frame identifier of the test packets
    /// </summary>
    private const uint FrameIdentifier = 4711;

    /// <summary>
    /// Game version of the synthetic frames of the learning rule tests
    /// </summary>
    private const int GameVersion = 2025;

    /// <summary>
    /// Height of the synthetic circular track in meters
    /// </summary>
    private const float TrackHeight = 5f;

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Frame identifier of the last frame sent by <see cref="AddFrame"/>
    /// </summary>
    private uint _frameIdentifier;

    #endregion // Fields

    #region Static methods

    /// <summary>
    /// Creates the state of a car whose position lies on the circular track at its lap distance
    /// </summary>
    /// <param name="carIndex">Index of the car</param>
    /// <param name="lapDistance">Lap distance in meters</param>
    /// <param name="driverStatus">Driver status</param>
    /// <param name="pitStatus">Pit status</param>
    /// <returns>State of the car in a frame</returns>
    private static (int CarIndex, float LapDistance, float PositionDistance, DriverStatus DriverStatus, PitStatus PitStatus) CreateCar(int carIndex, float lapDistance, DriverStatus driverStatus = DriverStatus.FlyingLap, PitStatus pitStatus = PitStatus.None)
    {
        return (carIndex, lapDistance, lapDistance, driverStatus, pitStatus);
    }

    /// <summary>
    /// Creates the lap distances of a car driving at a constant speed, wrapped at the start/finish line
    /// </summary>
    /// <param name="firstLapDistance">Lap distance of the first frame in meters</param>
    /// <param name="distance">Driven distance in meters</param>
    /// <param name="step">Driven distance between two frames in meters</param>
    /// <returns>Lap distances of the frames</returns>
    private static IEnumerable<float> GetLapDistances(float firstLapDistance, float distance, float step)
    {
        return Enumerable.Range(0, (int)(distance / step) + 1)
                         .Select(index => (firstLapDistance + (index * step)) % TrackLength);
    }

    /// <summary>
    /// Creates the lap distances of a car passing the middle of every segment of 5 meters that the filter accepts, over
    /// the given number of segment passes
    /// </summary>
    /// <param name="segmentPasses">Number of segments passed, a lap has 1000 segments</param>
    /// <param name="isSegmentDriven">Returns whether the car sends a position in the segment with the given index</param>
    /// <returns>Lap distances of the frames</returns>
    private static IEnumerable<float> GetSegmentLapDistances(int segmentPasses, Func<int, bool> isSegmentDriven)
    {
        var segmentCount = TrackLength / 5;

        return Enumerable.Range(0, segmentPasses)
                         .Select(index => index % segmentCount)
                         .Where(isSegmentDriven)
                         .Select(segmentIndex => (segmentIndex * 5f) + 2.5f);
    }

    /// <summary>
    /// Creates lap data with the first two cars on a flying lap
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <returns>Lap data of all cars</returns>
    private static ILapDataComplete CreateLapData(int gameVersion)
    {
        var lapData = TrackShapeTestData.CreateEmptyLapData(gameVersion);

        lapData.LapData[0] = TrackShapeTestData.CreateCarLapData(gameVersion, 120f, PitStatus.None, DriverStatus.FlyingLap, ResultStatus.Active);
        lapData.LapData[1] = TrackShapeTestData.CreateCarLapData(gameVersion, 135f, PitStatus.None, DriverStatus.FlyingLap, ResultStatus.Active);

        return lapData;
    }

    /// <summary>
    /// Creates lap data with every car of the packet on a flying lap at the same lap distance
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="carCount">Number of cars</param>
    /// <returns>Lap data of all cars</returns>
    private static ILapDataComplete CreateLapDataAllCarsOnTrack(int gameVersion, int carCount)
    {
        var lapData = TrackShapeTestData.CreateEmptyLapData(gameVersion);

        foreach (var carIndex in Enumerable.Range(0, carCount))
        {
            lapData.LapData[carIndex] = TrackShapeTestData.CreateCarLapData(gameVersion, 100f + (carIndex * 10f), PitStatus.None, DriverStatus.OnTrack, ResultStatus.Active);
        }

        return lapData;
    }

    /// <summary>
    /// Reads a recorded motion packet of the given game version from the sample data
    /// </summary>
    /// <param name="fileName">Name of the sample packet file</param>
    /// <returns>Motion data of the packet</returns>
    private static MotionData ReadMotionPacket(string fileName)
    {
        var receivedData = new ReceivedPacketData();

        receivedData.SetRawData(File.ReadAllBytes(Path.Combine("SampleData", fileName)));

        Assert.IsNotNull(receivedData.PacketHeader, $"Header of {fileName} could not be parsed!");

        var motionData = new PacketAnalyzer().GetMotionData(receivedData.PacketHeader, receivedData.PacketRawData);

        Assert.IsInstanceOfType<MotionData>(motionData, $"{fileName} was not transformed into motion data!");

        return (MotionData)motionData;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that the positions are taken over when the lap data follows the motion data of the same frame, which is the order the game sends them
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void TrackShapeRecorderAddLapDataAfterMotionOfSameFrameAddsPositions(int gameVersion)
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        var motionSamples = recorder.AddMotion(FrameIdentifier, TrackShapeTestData.CreateMotion(gameVersion));
        var lapDataSamples = recorder.AddLapData(FrameIdentifier, CreateLapData(gameVersion));

        Assert.AreEqual(0, motionSamples, $"F1 {gameVersion}: Motion data alone must not produce a position!");
        Assert.AreEqual(2, lapDataSamples, $"F1 {gameVersion}: Both cars on track must produce a position!");
        Assert.AreEqual(2, recorder.Builder.SampleCount, $"F1 {gameVersion}: The builder must contain the positions of both cars!");
        Assert.AreEqual(2, recorder.Builder.FilledSegments, $"F1 {gameVersion}: The positions must be sorted by the lap distance of their car!");
    }

    /// <summary>
    /// Verifies that the positions are taken over when the motion data follows the lap data of the same frame
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void TrackShapeRecorderAddMotionAfterLapDataOfSameFrameAddsPositions(int gameVersion)
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        var lapDataSamples = recorder.AddLapData(FrameIdentifier, CreateLapData(gameVersion));
        var motionSamples = recorder.AddMotion(FrameIdentifier, TrackShapeTestData.CreateMotion(gameVersion));

        Assert.AreEqual(0, lapDataSamples, $"F1 {gameVersion}: Lap data alone must not produce a position!");
        Assert.AreEqual(2, motionSamples, $"F1 {gameVersion}: Both cars on track must produce a position!");
    }

    /// <summary>
    /// Verifies that motion and lap data of different frames are not combined, because the car moved in between
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void TrackShapeRecorderAddLapDataOfOtherFrameAddsNoPosition(int gameVersion)
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        recorder.AddMotion(FrameIdentifier, TrackShapeTestData.CreateMotion(gameVersion));

        var samples = recorder.AddLapData(FrameIdentifier + 1, CreateLapData(gameVersion));

        Assert.AreEqual(0, samples, $"F1 {gameVersion}: Packets of different frames must not be combined!");
        Assert.AreEqual(0, recorder.Builder.SampleCount, $"F1 {gameVersion}: The builder must not contain a position!");
    }

    /// <summary>
    /// Verifies that a frame is only used once, even when a packet of the frame is received twice
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void TrackShapeRecorderAddMotionOfAlreadyPairedFrameAddsNoPosition(int gameVersion)
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        recorder.AddMotion(FrameIdentifier, TrackShapeTestData.CreateMotion(gameVersion));
        recorder.AddLapData(FrameIdentifier, CreateLapData(gameVersion));

        var samples = recorder.AddMotion(FrameIdentifier, TrackShapeTestData.CreateMotion(gameVersion));

        Assert.AreEqual(0, samples, $"F1 {gameVersion}: An already paired frame must not be used again!");
        Assert.AreEqual(2, recorder.Builder.SampleCount, $"F1 {gameVersion}: Only the positions of the first pairing must be kept!");
    }

    /// <summary>
    /// Verifies that a finished recording takes over no further positions
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void TrackShapeRecorderAddPacketsAfterFinishAddsNoPosition(int gameVersion)
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength)
                       {
                           IsFinished = true
                       };

        var motionSamples = recorder.AddMotion(FrameIdentifier, TrackShapeTestData.CreateMotion(gameVersion));
        var lapDataSamples = recorder.AddLapData(FrameIdentifier, CreateLapData(gameVersion));

        Assert.AreEqual(0, motionSamples + lapDataSamples, $"F1 {gameVersion}: A finished recording must not take over positions!");
        Assert.AreEqual(0, recorder.Builder.SampleCount, $"F1 {gameVersion}: The builder must not contain a position!");
    }

    /// <summary>
    /// Verifies that the positions of a recorded motion packet are taken over for every car on track
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="fileName">Name of the sample packet file</param>
    /// <param name="carCount">Number of cars in the packet</param>
    [TestMethod]
    [DataRow(2021, "F1-2021-Motion.packet", 22)]
    [DataRow(2022, "F1-2022-Motion.packet", 22)]
    [DataRow(2023, "F1-2023-Motion.packet", 22)]
    [DataRow(2024, "F1-2024-Motion.packet", 22)]
    [DataRow(2025, "F1-2025-Motion.packet", ConstData.F12025MaxCars)]
    [DataRow(2026, "F1-2026-Motion.packet", ConstData.F12026MaxCars)]
    public void TrackShapeRecorderAddRecordedMotionPacketAddsPositionOfEveryCar(int gameVersion, string fileName, int carCount)
    {
        var motionData = ReadMotionPacket(fileName);
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        Assert.IsNotNull(motionData.PacketData, $"{fileName} contains no motion data!");

        recorder.AddLapData(motionData.PacketHeader.FrameIdentifier, CreateLapDataAllCarsOnTrack(gameVersion, carCount));

        var samples = recorder.AddMotion(motionData.PacketHeader.FrameIdentifier, motionData.PacketData);

        Assert.AreEqual(carCount, samples, $"F1 {gameVersion}: The recorded position of every car on track must be taken over!");
        Assert.AreEqual(carCount, recorder.Builder.FilledSegments, $"F1 {gameVersion}: Every car must fill the segment of its lap distance!");
    }

    /// <summary>
    /// Verifies which cars describe the race track: only active cars on track outside of the pit lane
    /// </summary>
    /// <param name="pitStatus">Pit status</param>
    /// <param name="driverStatus">Driver status</param>
    /// <param name="resultStatus">Result status</param>
    /// <param name="isOnRaceTrack">Expected result</param>
    [TestMethod]
    [DataRow(PitStatus.None, DriverStatus.FlyingLap, ResultStatus.Active, true)]
    [DataRow(PitStatus.None, DriverStatus.InLap, ResultStatus.Active, true)]
    [DataRow(PitStatus.None, DriverStatus.OutLap, ResultStatus.Active, true)]
    [DataRow(PitStatus.None, DriverStatus.OnTrack, ResultStatus.Active, true)]
    [DataRow(PitStatus.Pitting, DriverStatus.InLap, ResultStatus.Active, false)]
    [DataRow(PitStatus.InPit, DriverStatus.InLap, ResultStatus.Active, false)]
    [DataRow(PitStatus.Unknown, DriverStatus.FlyingLap, ResultStatus.Active, false)]
    [DataRow(PitStatus.None, DriverStatus.InGarage, ResultStatus.Active, false)]
    [DataRow(PitStatus.None, DriverStatus.Unknown, ResultStatus.Active, false)]
    [DataRow(PitStatus.None, DriverStatus.FlyingLap, ResultStatus.Inactive, false)]
    [DataRow(PitStatus.None, DriverStatus.FlyingLap, ResultStatus.Retired, false)]
    [DataRow(PitStatus.None, DriverStatus.FlyingLap, ResultStatus.Finished, false)]
    public void TrackShapeRecorderIsOnRaceTrackReturnsExpectedResult(PitStatus pitStatus, DriverStatus driverStatus, ResultStatus resultStatus, bool isOnRaceTrack)
    {
        var lapData = TrackShapeTestData.CreateCarLapData(2025, 120f, pitStatus, driverStatus, resultStatus);

        var result = TrackShapeRecorder.IsOnRaceTrack(lapData);

        Assert.AreEqual(isOnRaceTrack, result, $"A car with pit status {pitStatus}, driver status {driverStatus} and result status {resultStatus} was classified wrongly!");
    }

    /// <summary>
    /// Verifies that cars in the pit lane do not contribute positions, the pit lane is no part of the race track
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [DataRow(2021)]
    [DataRow(2022)]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void TrackShapeRecorderAddLapDataCarInPitLaneAddsOnlyCarOnTrack(int gameVersion)
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);
        var lapData = CreateLapData(gameVersion);

        lapData.LapData[1] = TrackShapeTestData.CreateCarLapData(gameVersion, 135f, PitStatus.Pitting, DriverStatus.InLap, ResultStatus.Active);

        recorder.AddMotion(FrameIdentifier, TrackShapeTestData.CreateMotion(gameVersion));

        var samples = recorder.AddLapData(FrameIdentifier, lapData);

        Assert.AreEqual(1, samples, $"F1 {gameVersion}: Only the car on the race track must produce a position!");
    }

    /// <summary>
    /// Verifies that one lap of one car is not stored, although it covers the whole lap: its only crossing of the
    /// start/finish line is its first one and completes no lap
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void TrackShapeRecorderAddLapDataOneLapOfOneCarIsNotReadyToStore()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(0f, TrackLength + 9f, 3f));

        Assert.IsTrue(recorder.Builder.IsComplete, "The driven lap must cover the whole track!");
        Assert.AreEqual(0, recorder.CompletedLaps, "The first crossing of the car must not complete a lap!");
        Assert.IsFalse(recorder.IsReadyToStore, "One lap of one car must never be ready to store!");
    }

    /// <summary>
    /// Verifies that the shape is ready to store after three crossings of one car, the second and the third crossing
    /// complete a lap each
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void TrackShapeRecorderAddLapDataTwoCompletedLapsIsReadyToStore()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(0f, (3 * TrackLength) + 9f, 3f));

        Assert.AreEqual(TrackShapeRecorder.MinCompletedLaps, recorder.CompletedLaps, "The second and the third crossing must each complete a lap!");
        Assert.IsTrue(recorder.IsReadyToStore, "Two completed laps of a covered track must be ready to store!");
    }

    /// <summary>
    /// Verifies that a shape with two completed laps and no gap longer than 50 meters is not stored while less than
    /// 90 % of the segments hold a position: every seventh segment stays empty, so 857 of 1000 segments are filled
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void TrackShapeRecorderAddLapDataFilledRatioBelowMinimumIsNotReadyToStore()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetSegmentLapDistances(3002, segmentIndex => segmentIndex % 7 != 0));

        Assert.IsTrue(recorder.Builder.IsComplete, "A gap of one segment must not make the track incomplete!");
        Assert.AreEqual(TrackShapeRecorder.MinCompletedLaps, recorder.CompletedLaps, "The second and the third crossing must each complete a lap!");
        Assert.IsFalse(recorder.IsReadyToStore, "A filled ratio of 85.7 % must not be ready to store!");
    }

    /// <summary>
    /// Verifies that the first crossing of another car, which completes no lap, stores the shape once all conditions
    /// hold: car 0 completes two laps while 101 segments stay empty (89.9 %), car 1 fills two of them (90.1 %) and
    /// crosses the start/finish line for its first time
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void TrackShapeRecorderAddLapDataUncountedCrossingAfterTwoLapsIsReadyToStore()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetSegmentLapDistances(3001, segmentIndex => segmentIndex % 10 != 5 && segmentIndex != 993));

        Assert.AreEqual(TrackShapeRecorder.MinCompletedLaps, recorder.CompletedLaps, "Car 0 must complete two laps!");
        Assert.IsFalse(recorder.IsReadyToStore, "A filled ratio of 89.9 % must not be ready to store!");

        DriveCar(recorder, 1, [4967.5f, 4977.5f, 4987.5f, 4997.5f, 2.5f]);

        Assert.AreEqual(TrackShapeRecorder.MinCompletedLaps, recorder.CompletedLaps, "The first crossing of car 1 must not complete a lap!");
        Assert.IsTrue(recorder.IsReadyToStore, "The crossing of car 1 must store the shape once all conditions hold!");
    }

    /// <summary>
    /// Verifies that the first crossing of a car completes no lap, only its second one does
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void TrackShapeRecorderAddLapDataFirstCrossingCountsNoLap()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(4000f, TrackLength + 1009f, 3f));

        Assert.AreEqual(1, recorder.CompletedLaps, "Of two crossings only the second one must complete a lap!");
    }

    /// <summary>
    /// Verifies that a flying lap ending in an in-lap is completed: the car is followed on its in-lap, although its
    /// positions are not used
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void TrackShapeRecorderAddLapDataFlyingLapIntoInLapCountsLap()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(4990f, TrackLength + 3f, 3f));

        AddFrame(recorder, CreateCar(0, 1f, DriverStatus.InLap));

        Assert.AreEqual(1, recorder.CompletedLaps, "The crossing into the in-lap must complete the flying lap!");
    }

    /// <summary>
    /// Verifies that a flashback taking the car back across the start/finish line, followed by its crossing the line
    /// again, completes no extra lap
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void TrackShapeRecorderAddLapDataFlashbackAcrossStartLineCountsNoExtraLap()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(4990f, TrackLength + 15f, 3f));

        var lapsBeforeFlashback = recorder.CompletedLaps;

        DriveCar(recorder, 0, [10f, 4990f, 5f]);

        Assert.AreEqual(1, lapsBeforeFlashback, "The car must complete one lap before the flashback!");
        Assert.AreEqual(lapsBeforeFlashback, recorder.CompletedLaps, "The crossing after the flashback must not complete a lap!");
    }

    /// <summary>
    /// Verifies that the first crossing after a car returned from the pit lane to the race track completes no lap
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void TrackShapeRecorderAddLapDataCarBackFromPitLaneCountsNoLap()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(4990f, TrackLength + 15f, 3f));

        var lapsBeforePitStop = recorder.CompletedLaps;

        AddFrame(recorder, CreateCar(0, 1700f, DriverStatus.InLap, PitStatus.Pitting));
        DriveCar(recorder, 0, [3400f, 4990f, 10f], DriverStatus.OutLap);

        Assert.AreEqual(1, lapsBeforePitStop, "The car must complete one lap before the pit stop!");
        Assert.AreEqual(lapsBeforePitStop, recorder.CompletedLaps, "The first crossing after the pit lane must not complete a lap!");
    }

    /// <summary>
    /// Verifies that a flashback within the lap, which moves the car back by less than half of the track, is no crossing
    /// of the start/finish line: after one crossing the car drives to 4799 m, jumps back to 4000 m and crosses the line
    /// again, which completes one lap
    /// </summary>
    [TestMethod]
    [TestCategory("AC8")]
    public void TrackShapeRecorderAddLapDataFlashbackWithinLapCountsNoCrossing()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(4990f, 15f, 3f));
        DriveCar(recorder, 0, GetLapDistances(5f, 4794f, 3f));
        DriveCar(recorder, 0, GetLapDistances(4000f, 1015f, 3f));

        Assert.AreEqual(1, recorder.CompletedLaps, "Only the crossing after the flashback must complete a lap!");
    }

    /// <summary>
    /// Verifies that a negative lap distance of a car on its out-lap, rising past 0, is no crossing of the start/finish
    /// line: the first real crossing is the first one of the car and completes no lap. This pins the current behavior
    /// </summary>
    [TestMethod]
    [TestCategory("AC8")]
    public void TrackShapeRecorderAddLapDataNegativeLapDistanceOnOutLapCountsNoCrossing()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(-300f, 297f, 3f), DriverStatus.OutLap);
        DriveCar(recorder, 0, GetLapDistances(0f, 5007f, 3f), DriverStatus.OutLap);

        Assert.AreEqual(0, recorder.CompletedLaps, "The rise of the lap distance from below 0 to 0 must not count as a crossing!");
    }

    /// <summary>
    /// Verifies that a pass of the pit lane across the start/finish line completes no lap: after one crossing the car
    /// drives to 4898 m, a frame in the pit lane at 4950 m follows and the car is back on its out-lap at 200 m
    /// </summary>
    [TestMethod]
    [TestCategory("AC8")]
    public void TrackShapeRecorderAddLapDataPitLaneAcrossStartLineCountsNoLap()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        DriveCar(recorder, 0, GetLapDistances(4990f, 15f, 3f));
        DriveCar(recorder, 0, GetLapDistances(5f, 4893f, 3f));
        AddFrame(recorder, CreateCar(0, 4950f, DriverStatus.InLap, PitStatus.Pitting));
        DriveCar(recorder, 0, [200f], DriverStatus.OutLap);

        Assert.AreEqual(0, recorder.CompletedLaps, "A pass of the pit lane across the line must not complete a lap!");
    }

    /// <summary>
    /// Verifies that a car on its in-lap, which may drive into the pit entry, contributes no position, while another
    /// car of the same frame does
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void TrackShapeRecorderAddLapDataCarOnInLapAddsNoPosition()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        var samples = AddFrame(recorder, CreateCar(0, 100f, DriverStatus.InLap), CreateCar(1, 200f));

        Assert.AreEqual(1, samples, "Only the car on its flying lap must produce a position!");
        Assert.AreEqual(1, recorder.Builder.SampleCount, "The builder must not contain the position of the car on its in-lap!");
    }

    /// <summary>
    /// Verifies that a standing or crawling car only contributes positions at least 0.5 meters away from its last
    /// accepted position: 60 identical positions add one, positions 0.3 meters apart add every second one
    /// </summary>
    /// <param name="step">Distance between two positions in meters</param>
    /// <param name="frameCount">Number of frames</param>
    /// <param name="expectedSamples">Expected number of positions taken over</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow(0f, 60, 1)]
    [DataRow(0.3f, 10, 5)]
    public void TrackShapeRecorderAddLapDataStandingCarAddsOnePosition(float step, int frameCount, int expectedSamples)
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        var samples = DriveCar(recorder, 0, Enumerable.Range(0, frameCount).Select(index => 100f + (index * step)));

        Assert.AreEqual(expectedSamples, samples, $"Positions {step} meters apart must only be taken over every 0.5 meters!");
        Assert.AreEqual(expectedSamples, recorder.Builder.SampleCount, $"The builder must only contain the positions {step} meters apart that were taken over!");
    }

    /// <summary>
    /// Verifies that a position the builder rejects (lap distance before the start/finish line) does not become the
    /// last accepted position: the following position 0.3 meters from the rejected one but 2.3 meters from the last
    /// accepted one is taken over, the same position once more is not
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TrackShapeRecorderAddLapDataRejectedPositionKeepsLastAcceptedPosition()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        AddFrame(recorder, CreateCar(0, 100f));
        AddFrame(recorder, (0, -1f, 102f, DriverStatus.FlyingLap, PitStatus.None));
        AddFrame(recorder, CreateCar(0, 102.3f));
        AddFrame(recorder, CreateCar(0, 102.3f));

        Assert.AreEqual(2, recorder.Builder.SampleCount, "Only the positions at 100 and 102.3 meters must be taken over!");
    }

    /// <summary>
    /// Verifies that two cars standing at the same spot are judged separately, each contributes its own first position
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TrackShapeRecorderAddLapDataTwoCarsAtSameSpotAddBothPositions()
    {
        var recorder = new TrackShapeRecorder(TrackDbId, TrackLength);

        AddFrame(recorder, CreateCar(0, 100f), CreateCar(1, 100f));
        AddFrame(recorder, CreateCar(0, 100f), CreateCar(1, 100f));

        Assert.AreEqual(2, recorder.Builder.SampleCount, "Each standing car must contribute exactly its first position!");
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Sends the motion and lap data of the next frame with the given cars on the circular track, every other car is inactive
    /// </summary>
    /// <param name="recorder">Recorder</param>
    /// <param name="cars">Cars of the frame; the position lies on the circle at <c>PositionDistance</c></param>
    /// <returns>Number of positions taken over</returns>
    private int AddFrame(TrackShapeRecorder recorder, params (int CarIndex, float LapDistance, float PositionDistance, DriverStatus DriverStatus, PitStatus PitStatus)[] cars)
    {
        var motion = TrackShapeTestData.CreateMotion(GameVersion);
        var lapData = TrackShapeTestData.CreateEmptyLapData(GameVersion);
        var radius = TrackLength / (2 * Math.PI);

        foreach (var car in cars)
        {
            var angle = 2 * Math.PI * car.PositionDistance / TrackLength;

            motion.CarMotionData[car.CarIndex].WorldPositionX = (float)(radius * Math.Cos(angle));
            motion.CarMotionData[car.CarIndex].WorldPositionY = TrackHeight;
            motion.CarMotionData[car.CarIndex].WorldPositionZ = (float)(radius * Math.Sin(angle));
            lapData.LapData[car.CarIndex] = TrackShapeTestData.CreateCarLapData(GameVersion, car.LapDistance, car.PitStatus, car.DriverStatus, ResultStatus.Active);
        }

        _frameIdentifier++;

        recorder.AddMotion(_frameIdentifier, motion);

        return recorder.AddLapData(_frameIdentifier, lapData);
    }

    /// <summary>
    /// Sends one frame per lap distance with one car on the circular track
    /// </summary>
    /// <param name="recorder">Recorder</param>
    /// <param name="carIndex">Index of the car</param>
    /// <param name="lapDistances">Lap distances of the frames</param>
    /// <param name="driverStatus">Driver status of the car</param>
    /// <returns>Number of positions taken over</returns>
    private int DriveCar(TrackShapeRecorder recorder, int carIndex, IEnumerable<float> lapDistances, DriverStatus driverStatus = DriverStatus.FlyingLap)
    {
        return lapDistances.Sum(lapDistance => AddFrame(recorder, CreateCar(carIndex, lapDistance, driverStatus)));
    }

    #endregion // Private methods
}