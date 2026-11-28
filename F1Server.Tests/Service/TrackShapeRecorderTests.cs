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

    #endregion // Constants

    #region Static methods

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

    #endregion // Methods
}