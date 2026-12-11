using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Class to test lap data packet files
/// </summary>
[TestClass]
public class PacketLapData2022Tests
{
    #region Constants

    /// <summary>
    /// Number of cars of an F1 2022 lap data packet
    /// </summary>
    private const int SyntheticCarCount = 22;

    #endregion // Constants

    #region Fields

    private static PacketAnalyzer _packetAnalyzer = null!;
    private static ReceivedPacketData _packetData = null!;

    #endregion // Fields

    #region Initializer/Cleanup

    /// <summary>
    /// Class initializer
    /// </summary>
    /// <param name="testContext">Context</param>
    [ClassInitialize]
    public static void PacketLapDataInit(TestContext testContext)
    {
        var isFile = File.Exists(@"SampleData/F1-2022-LapData.packet");

        if (isFile)
        {
            _packetAnalyzer = new PacketAnalyzer();

            var fileContent = File.ReadAllBytes(@"SampleData/F1-2022-LapData.packet");

            _packetData = new ReceivedPacketData();

            _packetData.SetRawData(fileContent);

            var isCorrect = _packetData.PacketHeader != null;

            Assert.IsTrue(isCorrect, "Initialize of lap data packets failed!");
        }
        else
        {
            Assert.IsTrue(isFile, "File F1-2022-LapData.packet is missing!");
        }
    }

    #endregion // Initializer/Cleanup

    #region Static methods

    /// <summary>
    /// Writes one F1 2022 lap data record in spec field order
    /// </summary>
    /// <param name="writer">Packet writer</param>
    /// <param name="times">Last lap time and current lap time</param>
    /// <param name="shorts">Sector 1 time, sector 2 time, pit lane time in lane and pit stop timer</param>
    /// <param name="floats">Lap distance, total distance and safety car delta</param>
    /// <param name="bytes">Position, lap number, pit status, number of pit stops, sector, invalid flag, penalties, warnings, unserved drive through penalties, unserved stop and go penalties, grid position, driver status, result status, pit lane timer active flag and pit stop should serve penalty flag</param>
    private static void WriteCar(SyntheticPacketWriter writer, uint[] times, ushort[] shorts, float[] floats, byte[] bytes)
    {
        writer.WriteUInt32(times[0]);
        writer.WriteUInt32(times[1]);
        writer.WriteUInt16(shorts[0]);
        writer.WriteUInt16(shorts[1]);
        writer.WriteFloat(floats[0]);
        writer.WriteFloat(floats[1]);
        writer.WriteFloat(floats[2]);

        for (var index = 0; index < 14; index++)
        {
            writer.WriteByte(bytes[index]);
        }

        writer.WriteUInt16(shorts[2]);
        writer.WriteUInt16(shorts[3]);
        writer.WriteByte(bytes[14]);
    }

    /// <summary>
    /// Decodes a synthetic packet whose first and last car carry distinct values
    /// </summary>
    /// <returns>Decoded lap data of all cars</returns>
    private static ILapDataComplete DecodeSynthetic()
    {
        var writer = new SyntheticPacketWriter(2022, ConstData.F12022HeaderSize, ConstData.F12022TotalLapSize);

        WriteCar(writer,
                 [91250, 45500],
                 [30251, 31502, 12345, 6789],
                 [1234.5f, 5678.25f, 3.75f],
                 [3, 7, 2, 4, 1, 0, 5, 6, 2, 1, 9, 3, 4, 0, 0]);

        writer.MoveTo((SyntheticCarCount - 1) * ConstData.F12022LapSize);

        WriteCar(writer,
                 [101500, 55250],
                 [33501, 34502, 23456, 12346],
                 [2345.75f, 6789.5f, 4.25f],
                 [22, 8, 1, 3, 2, 1, 6, 7, 1, 3, 21, 4, 3, 1, 1]);

        writer.MoveTo(SyntheticCarCount * ConstData.F12022LapSize);
        writer.WriteByte(17);
        writer.WriteByte(5);

        var lapData = new PacketAnalyzer().GetLapData(writer.CreatePacketHeader(), writer.Content);

        if (lapData is LapData data && data.PacketData is ILapDataComplete complete && complete.LapData.Length == SyntheticCarCount)
        {
            return complete;
        }

        Assert.Fail("Synthetic F1 2022 lap data packet did not produce 22 lap data records!");

        return new LapDataComplete2022();
    }

    /// <summary>
    /// Decodes the synthetic packet and returns the lap data of one car
    /// </summary>
    /// <param name="carIndex">Index of the car</param>
    /// <returns>Decoded lap data of the car</returns>
    private static LapData2022 DecodeSyntheticCar(int carIndex)
    {
        if (DecodeSynthetic().LapData[carIndex] is LapData2022 car)
        {
            return car;
        }

        Assert.Fail("Synthetic F1 2022 lap data packet did not produce an F1 2022 lap data record!");

        return new LapData2022();
    }

    #endregion // Static methods

    #region Methods F1 2022

    /// <summary>
    /// Check whether the given file has a correct lap data content
    /// </summary>
    [TestMethod]
    public void PacketLapDataCheckLapData2022IsCorrectPacketType()
    {
        var isCorrect = _packetData.PacketHeader?.PacketType == PacketTypes.LapData;

        Assert.IsTrue(isCorrect, "Packet is not a lap data packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2022 packet
    /// </summary>
    [TestMethod]
    public void PacketLapDataCheckLapData2022IsCorrectGameVersion()
    {
        var isCorrect = _packetData.PacketHeader?.GameVersion == 2022;

        Assert.IsTrue(isCorrect, "Packet is not a F1 2022 packet");
    }

    /// <summary>
    /// Check whether the analyzer construct the correct class object
    /// </summary>
    [TestMethod]
    public void PacketLapDataCheckLapData2022IsLapDataObject()
    {
        if (_packetData.PacketHeader != null)
        {
            var isCorrect = false;
            var lapData = _packetAnalyzer.GetLapData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2022-LapData.packet"));

            if (lapData is LapData data && data.PacketData is ILapDataComplete dataComplete)
            {
                isCorrect = dataComplete.LapData is ILapData2022[];
            }

            Assert.IsTrue(isCorrect, "Packet is not a lap data packet");
        }
        else
        {
            Assert.IsNull(_packetData.PacketHeader, "Invalid F1 2022 packet header!");
        }
    }

    /// <summary>
    /// Check if only one car is in session
    /// </summary>
    [TestMethod]
    public void PacketLapDataCarsOnLap2022Expected22()
    {
        if (_packetData.PacketHeader != null)
        {
            var lapData = _packetAnalyzer.GetLapData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2022-LapData.packet"));

            if (lapData is LapData lapInfo && lapInfo.PacketData is ILapDataComplete data && data.LapData is ILapData2022[])
            {
                var cars = data.LapData.Count(l => l.IsEmpty == false);

                Assert.AreEqual(22, cars, "Number of cars is wrong!");
            }
            else
            {
                Assert.Fail("Invalid lap format, expected F1 2022!");
            }
        }
        else
        {
            Assert.IsNull(_packetData.PacketHeader, "Invalid F1 2022 packet header!");
        }
    }

    /// <summary>
    /// Check every field of the first car of a synthetic packet
    /// </summary>
    [TestMethod]
    [TestCategory("AC8")]
    public void PacketLapDataSyntheticFirstCar2022ExpectedValues()
    {
        var car = DecodeSyntheticCar(0);

        Assert.AreEqual(91250u, car.LastLapTime, "Incorrect last lap time!");
        Assert.AreEqual(45500u, car.CurrentLapTime, "Incorrect current lap time!");
        Assert.AreEqual((ushort)30251, car.Sector1Time, "Incorrect sector 1 time!");
        Assert.AreEqual((ushort)31502, car.Sector2Time, "Incorrect sector 2 time!");
        Assert.AreEqual(1234.5f, car.LapDistance, "Incorrect lap distance!");
        Assert.AreEqual(5678.25f, car.TotalDistance, "Incorrect total distance!");
        Assert.AreEqual(3.75f, car.SafetyCarDelta, "Incorrect safety car delta!");
        Assert.AreEqual((ushort)3, car.CarPosition, "Incorrect car position!");
        Assert.AreEqual((ushort)7, car.CurrentLapNumber, "Incorrect lap number!");
        Assert.AreEqual(PitStatus.InPit, car.CurrentPitStatus, "Incorrect pit status!");
        Assert.AreEqual((ushort)4, car.NumberPitStops, "Incorrect number of pit stops!");
        Assert.AreEqual(Sector.Sector2, car.CurrentSector, "Incorrect sector!");
        Assert.IsFalse(car.IsCurrentLapInvalid, "Lap must be valid!");
        Assert.AreEqual((ushort)5, car.TimePenalties, "Incorrect time penalties!");
        Assert.AreEqual((ushort)6, car.Warnings, "Incorrect warnings!");
        Assert.AreEqual((ushort)2, car.NumberUnservedDriveThroughPens, "Incorrect unserved drive through penalties!");
        Assert.AreEqual((ushort)1, car.NumberUnservedStopAndGoPenalties, "Incorrect unserved stop and go penalties!");
        Assert.AreEqual((ushort)9, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual(DriverStatus.OutLap, car.CurrentDriverStatus, "Incorrect driver status!");
        Assert.AreEqual(ResultStatus.DidNotFinish, car.CurrentResultStatus, "Incorrect result status!");
        Assert.IsFalse(car.IsPitLaneTimerActive, "Pit lane timer must be inactive!");
        Assert.AreEqual((ushort)12345, car.PitLaneTimeInLane, "Incorrect pit lane time in lane!");
        Assert.AreEqual((ushort)6789, car.PitStopTimer, "Incorrect pit stop timer!");
        Assert.IsFalse(car.PitStopShouldServePenalty, "Pit stop must not serve a penalty!");
    }

    /// <summary>
    /// Check every field of the last car of a synthetic packet
    /// </summary>
    [TestMethod]
    [TestCategory("AC8")]
    public void PacketLapDataSyntheticLastCar2022ExpectedValues()
    {
        var car = DecodeSyntheticCar(SyntheticCarCount - 1);

        Assert.AreEqual(101500u, car.LastLapTime, "Incorrect last lap time!");
        Assert.AreEqual(55250u, car.CurrentLapTime, "Incorrect current lap time!");
        Assert.AreEqual((ushort)33501, car.Sector1Time, "Incorrect sector 1 time!");
        Assert.AreEqual((ushort)34502, car.Sector2Time, "Incorrect sector 2 time!");
        Assert.AreEqual(2345.75f, car.LapDistance, "Incorrect lap distance!");
        Assert.AreEqual(6789.5f, car.TotalDistance, "Incorrect total distance!");
        Assert.AreEqual(4.25f, car.SafetyCarDelta, "Incorrect safety car delta!");
        Assert.AreEqual((ushort)22, car.CarPosition, "Incorrect car position!");
        Assert.AreEqual((ushort)8, car.CurrentLapNumber, "Incorrect lap number!");
        Assert.AreEqual(PitStatus.Pitting, car.CurrentPitStatus, "Incorrect pit status!");
        Assert.AreEqual((ushort)3, car.NumberPitStops, "Incorrect number of pit stops!");
        Assert.AreEqual(Sector.Sector3, car.CurrentSector, "Incorrect sector!");
        Assert.IsTrue(car.IsCurrentLapInvalid, "Lap must be invalid!");
        Assert.AreEqual((ushort)6, car.TimePenalties, "Incorrect time penalties!");
        Assert.AreEqual((ushort)7, car.Warnings, "Incorrect warnings!");
        Assert.AreEqual((ushort)1, car.NumberUnservedDriveThroughPens, "Incorrect unserved drive through penalties!");
        Assert.AreEqual((ushort)3, car.NumberUnservedStopAndGoPenalties, "Incorrect unserved stop and go penalties!");
        Assert.AreEqual((ushort)21, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual(DriverStatus.OnTrack, car.CurrentDriverStatus, "Incorrect driver status!");
        Assert.AreEqual(ResultStatus.Finished, car.CurrentResultStatus, "Incorrect result status!");
        Assert.IsTrue(car.IsPitLaneTimerActive, "Pit lane timer must be active!");
        Assert.AreEqual((ushort)23456, car.PitLaneTimeInLane, "Incorrect pit lane time in lane!");
        Assert.AreEqual((ushort)12346, car.PitStopTimer, "Incorrect pit stop timer!");
        Assert.IsTrue(car.PitStopShouldServePenalty, "Pit stop must serve a penalty!");
    }

    /// <summary>
    /// Check the time trial car indexes that trail the car records of a synthetic packet
    /// </summary>
    [TestMethod]
    [TestCategory("AC8")]
    public void PacketLapDataSyntheticTimeTrialIndexes2022ExpectedValues()
    {
        if (DecodeSynthetic() is ILapDataComplete2022 complete)
        {
            Assert.AreEqual((ushort)17, complete.TimeTrialPersonalBestCarIndex, "Incorrect time trial personal best car index!");
            Assert.AreEqual((ushort)5, complete.TimeTrialRivalCarIndex, "Incorrect time trial rival car index!");
        }
        else
        {
            Assert.Fail("Synthetic F1 2022 lap data packet did not produce an ILapDataComplete2022 object!");
        }
    }

    #endregion // Methods F1 2022
}