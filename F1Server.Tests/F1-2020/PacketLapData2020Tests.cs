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
public class PacketLapData2020Tests
{
    #region Constants

    /// <summary>
    /// Number of cars of an F1 2020 lap data packet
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
        var file = File.Exists(@"SampleData/F1-2020-LapData.packet");

        if (file)
        {
            _packetAnalyzer = new PacketAnalyzer();

            var fileContent = File.ReadAllBytes(@"SampleData/F1-2020-LapData.packet");

            _packetData = new ReceivedPacketData();

            _packetData.SetRawData(fileContent);

            var isCorrect = _packetData.PacketHeader != null;

            Assert.IsTrue(isCorrect, "Initialize of lap data packets failed!");
        }
        else
        {
            Assert.IsTrue(file, "File F1-2020-LapData.packet is missing!");
        }
    }

    #endregion // Initializer/Cleanup

    #region Static methods

    /// <summary>
    /// Writes one F1 2020 lap data record in spec field order
    /// </summary>
    /// <param name="writer">Packet writer</param>
    /// <param name="floats">Last lap time, current lap time, best lap time, lap distance, total distance, safety car delta</param>
    /// <param name="shorts">Sector 1 time, sector 2 time, best lap sector 1 to 3 time, best overall sector 1 to 3 time</param>
    /// <param name="bytes">Best lap number, best overall sector 1 to 3 lap number, position, lap number, pit status, sector, invalid flag, penalties, grid position, driver status, result status</param>
    private static void WriteCar(SyntheticPacketWriter writer, float[] floats, ushort[] shorts, byte[] bytes)
    {
        writer.WriteFloat(floats[0]);
        writer.WriteFloat(floats[1]);
        writer.WriteUInt16(shorts[0]);
        writer.WriteUInt16(shorts[1]);
        writer.WriteFloat(floats[2]);
        writer.WriteByte(bytes[0]);
        writer.WriteUInt16(shorts[2]);
        writer.WriteUInt16(shorts[3]);
        writer.WriteUInt16(shorts[4]);
        writer.WriteUInt16(shorts[5]);
        writer.WriteByte(bytes[1]);
        writer.WriteUInt16(shorts[6]);
        writer.WriteByte(bytes[2]);
        writer.WriteUInt16(shorts[7]);
        writer.WriteByte(bytes[3]);
        writer.WriteFloat(floats[3]);
        writer.WriteFloat(floats[4]);
        writer.WriteFloat(floats[5]);

        for (var index = 4; index < bytes.Length; index++)
        {
            writer.WriteByte(bytes[index]);
        }
    }

    /// <summary>
    /// Decodes a synthetic packet whose first and last car carry distinct values and returns the lap data of one car
    /// </summary>
    /// <param name="carIndex">Index of the car</param>
    /// <returns>Decoded lap data of the car</returns>
    private static LapData2020 DecodeSyntheticCar(int carIndex)
    {
        var writer = new SyntheticPacketWriter(2020, ConstData.F12020HeaderSize, ConstData.F12020TotalLapSize);

        WriteCar(writer,
                 [91.25f, 45.5f, 90.75f, 1234.5f, 5678.25f, 3.75f],
                 [30251, 31502, 29753, 30504, 31005, 28756, 29507, 30258],
                 [12, 4, 5, 6, 3, 7, 2, 1, 0, 5, 9, 3, 6]);

        writer.MoveTo((SyntheticCarCount - 1) * ConstData.F12020LapSize);

        WriteCar(writer,
                 [101.5f, 55.25f, 100.75f, 2345.75f, 6789.5f, 4.25f],
                 [33501, 34502, 32503, 33504, 34005, 31506, 32507, 33258],
                 [13, 8, 9, 10, 22, 8, 1, 2, 1, 6, 21, 4, 3]);

        var lapData = new PacketAnalyzer().GetLapData(writer.CreatePacketHeader(), writer.Content);

        if (lapData is LapData data && data.PacketData is ILapDataComplete complete && complete.LapData.Length == SyntheticCarCount && complete.LapData[carIndex] is LapData2020 car)
        {
            return car;
        }

        Assert.Fail("Synthetic F1 2020 lap data packet did not produce 22 F1 2020 lap data records!");

        return new LapData2020();
    }

    #endregion // Static methods

    #region Methods F1 2020

    /// <summary>
    /// Check whether the given file has a correct lap data content
    /// </summary>
    [TestMethod]
    public void PacketLapDataCheckLapData2020IsCorrectPacketType()
    {
        var isCorrect = _packetData.PacketHeader?.PacketType == PacketTypes.LapData;

        Assert.IsTrue(isCorrect, "Packet is not a lap data packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2020 packet
    /// </summary>
    [TestMethod]
    public void PacketLapDataCheckLapData2020IsCorrectGameVersion()
    {
        var isCorrect = _packetData.PacketHeader?.GameVersion == 2020;

        Assert.IsTrue(isCorrect, "Packet is not a F1 2020 packet");
    }

    /// <summary>
    /// Check whether the analyzer construct the correct class object
    /// </summary>
    [TestMethod]
    public void PacketLapDataCheckLapData2020IsLapDataObject()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");

        var isCorrect = false;
        var lapData = _packetAnalyzer.GetLapData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2020-LapData.packet"));

        if (lapData is LapData data && data.PacketData is ILapDataComplete dataComplete)
        {
            isCorrect = dataComplete.LapData is ILapData2020[];
        }

        Assert.IsTrue(isCorrect, "Packet is not a lap data packet");
    }

    /// <summary>
    /// Check if only one car is in session
    /// </summary>
    [TestMethod]
    public void PacketLapDataCarsOnLap2020ExpectedOne()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");

        var lapData = _packetAnalyzer.GetLapData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2020-LapData.packet"));

        if (lapData is LapData lapInfo && lapInfo.PacketData is ILapDataComplete data && data.LapData is ILapData2020[])
        {
            var cars = data.LapData.Count(l => l.IsEmpty == false);

            Assert.AreEqual(1, cars, "More than one car found!");
        }
        else
        {
            Assert.Fail("Invalid lap format, expected F1 2020!");
        }
    }

    /// <summary>
    /// Check every field of the first car of a synthetic packet
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void PacketLapDataSyntheticFirstCar2020ExpectedValues()
    {
        var car = DecodeSyntheticCar(0);

        Assert.AreEqual(91.25f, car.LastLapTime, "Incorrect last lap time!");
        Assert.AreEqual(45.5f, car.CurrentLapTime, "Incorrect current lap time!");
        Assert.AreEqual((ushort)30251, car.Sector1Time, "Incorrect sector 1 time!");
        Assert.AreEqual((ushort)31502, car.Sector2Time, "Incorrect sector 2 time!");
        Assert.AreEqual(90.75f, car.BestLapTime, "Incorrect best lap time!");
        Assert.AreEqual((ushort)12, car.BestLapNumber, "Incorrect best lap number!");
        Assert.AreEqual((ushort)29753, car.BestLapSector1Time, "Incorrect best lap sector 1 time!");
        Assert.AreEqual((ushort)30504, car.BestLapSector2Time, "Incorrect best lap sector 2 time!");
        Assert.AreEqual((ushort)31005, car.BestLapSector3Time, "Incorrect best lap sector 3 time!");
        Assert.AreEqual((ushort)28756, car.BestOverallSector1Time, "Incorrect best overall sector 1 time!");
        Assert.AreEqual((ushort)4, car.BestOverallSector1LapNumber, "Incorrect best overall sector 1 lap number!");
        Assert.AreEqual((ushort)29507, car.BestOverallSector2Time, "Incorrect best overall sector 2 time!");
        Assert.AreEqual((ushort)5, car.BestOverallSector2LapNumber, "Incorrect best overall sector 2 lap number!");
        Assert.AreEqual((ushort)30258, car.BestOverallSector3Time, "Incorrect best overall sector 3 time!");
        Assert.AreEqual((ushort)6, car.BestOverallSector3LapNumber, "Incorrect best overall sector 3 lap number!");
        Assert.AreEqual(1234.5f, car.LapDistance, "Incorrect lap distance!");
        Assert.AreEqual(5678.25f, car.TotalDistance, "Incorrect total distance!");
        Assert.AreEqual(3.75f, car.SafetyCarDelta, "Incorrect safety car delta!");
        Assert.AreEqual((ushort)3, car.CarPosition, "Incorrect car position!");
        Assert.AreEqual((ushort)7, car.CurrentLapNumber, "Incorrect lap number!");
        Assert.AreEqual(PitStatus.InPit, car.CurrentPitStatus, "Incorrect pit status!");
        Assert.AreEqual(Sector.Sector2, car.CurrentSector, "Incorrect sector!");
        Assert.IsFalse(car.IsCurrentLapInvalid, "Lap must be valid!");
        Assert.AreEqual((ushort)5, car.TimePenalties, "Incorrect time penalties!");
        Assert.AreEqual((ushort)9, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual(DriverStatus.OutLap, car.CurrentDriverStatus, "Incorrect driver status!");
        Assert.AreEqual(ResultStatus.Retired, car.CurrentResultStatus, "Incorrect result status!");
    }

    /// <summary>
    /// Check every field of the last car of a synthetic packet
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void PacketLapDataSyntheticLastCar2020ExpectedValues()
    {
        var car = DecodeSyntheticCar(SyntheticCarCount - 1);

        Assert.AreEqual(101.5f, car.LastLapTime, "Incorrect last lap time!");
        Assert.AreEqual(55.25f, car.CurrentLapTime, "Incorrect current lap time!");
        Assert.AreEqual((ushort)33501, car.Sector1Time, "Incorrect sector 1 time!");
        Assert.AreEqual((ushort)34502, car.Sector2Time, "Incorrect sector 2 time!");
        Assert.AreEqual(100.75f, car.BestLapTime, "Incorrect best lap time!");
        Assert.AreEqual((ushort)13, car.BestLapNumber, "Incorrect best lap number!");
        Assert.AreEqual((ushort)32503, car.BestLapSector1Time, "Incorrect best lap sector 1 time!");
        Assert.AreEqual((ushort)33504, car.BestLapSector2Time, "Incorrect best lap sector 2 time!");
        Assert.AreEqual((ushort)34005, car.BestLapSector3Time, "Incorrect best lap sector 3 time!");
        Assert.AreEqual((ushort)31506, car.BestOverallSector1Time, "Incorrect best overall sector 1 time!");
        Assert.AreEqual((ushort)8, car.BestOverallSector1LapNumber, "Incorrect best overall sector 1 lap number!");
        Assert.AreEqual((ushort)32507, car.BestOverallSector2Time, "Incorrect best overall sector 2 time!");
        Assert.AreEqual((ushort)9, car.BestOverallSector2LapNumber, "Incorrect best overall sector 2 lap number!");
        Assert.AreEqual((ushort)33258, car.BestOverallSector3Time, "Incorrect best overall sector 3 time!");
        Assert.AreEqual((ushort)10, car.BestOverallSector3LapNumber, "Incorrect best overall sector 3 lap number!");
        Assert.AreEqual(2345.75f, car.LapDistance, "Incorrect lap distance!");
        Assert.AreEqual(6789.5f, car.TotalDistance, "Incorrect total distance!");
        Assert.AreEqual(4.25f, car.SafetyCarDelta, "Incorrect safety car delta!");
        Assert.AreEqual((ushort)22, car.CarPosition, "Incorrect car position!");
        Assert.AreEqual((ushort)8, car.CurrentLapNumber, "Incorrect lap number!");
        Assert.AreEqual(PitStatus.Pitting, car.CurrentPitStatus, "Incorrect pit status!");
        Assert.AreEqual(Sector.Sector3, car.CurrentSector, "Incorrect sector!");
        Assert.IsTrue(car.IsCurrentLapInvalid, "Lap must be invalid!");
        Assert.AreEqual((ushort)6, car.TimePenalties, "Incorrect time penalties!");
        Assert.AreEqual((ushort)21, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual(DriverStatus.OnTrack, car.CurrentDriverStatus, "Incorrect driver status!");
        Assert.AreEqual(ResultStatus.Finished, car.CurrentResultStatus, "Incorrect result status!");
    }

    #endregion // Methods F1 2020
}