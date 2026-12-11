using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Class to test lap data packets of F1 2019 with synthetic packets
/// </summary>
[TestClass]
public class PacketLapData2019Tests
{
    #region Constants

    /// <summary>
    /// Number of cars of an F1 2019 lap data packet
    /// </summary>
    private const int CarCount = 20;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Writes one lap data record in spec field order
    /// </summary>
    /// <param name="writer">Packet writer</param>
    /// <param name="times">Last, current, best lap time, sector 1 and sector 2 time</param>
    /// <param name="distances">Lap distance, total distance and safety car delta</param>
    /// <param name="state">Position, lap number, pit status, sector, invalid flag, penalties, grid position, driver status, result status</param>
    private static void WriteCar(SyntheticPacketWriter writer, float[] times, float[] distances, byte[] state)
    {
        foreach (var time in times)
        {
            writer.WriteFloat(time);
        }

        foreach (var distance in distances)
        {
            writer.WriteFloat(distance);
        }

        foreach (var value in state)
        {
            writer.WriteByte(value);
        }
    }

    /// <summary>
    /// Creates a packet whose first and last car carry distinct values, all cars between stay zero
    /// </summary>
    /// <returns>Packet writer holding the packet</returns>
    private static SyntheticPacketWriter CreatePacket()
    {
        var writer = new SyntheticPacketWriter(2019, ConstData.F12019HeaderSize, ConstData.F12019TotalLapSize);

        WriteCar(writer, [91.25f, 45.5f, 90.75f, 30.25f, 31.5f], [1234.5f, 5678.25f, 3.75f], [3, 7, 2, 1, 0, 5, 9, 3, 6]);

        writer.MoveTo((CarCount - 1) * ConstData.F12019LapSize);

        WriteCar(writer, [101.5f, 55.25f, 100.75f, 33.5f, 34.25f], [2345.75f, 6789.5f, 4.25f], [20, 8, 1, 2, 1, 6, 18, 4, 3]);

        return writer;
    }

    /// <summary>
    /// Decodes the synthetic packet and returns the lap data of one car
    /// </summary>
    /// <param name="carIndex">Index of the car</param>
    /// <returns>Decoded lap data of the car</returns>
    private static LapData2019 DecodeCar(int carIndex)
    {
        var writer = CreatePacket();

        var lapData = new PacketAnalyzer().GetLapData(writer.CreatePacketHeader(), writer.Content);

        if (lapData is LapData data && data.PacketData is ILapDataComplete complete && complete.LapData.Length == CarCount && complete.LapData[carIndex] is LapData2019 car)
        {
            return car;
        }

        Assert.Fail("Synthetic F1 2019 lap data packet did not produce 20 F1 2019 lap data records!");

        return new LapData2019();
    }

    #endregion // Static methods

    #region Methods F1 2019

    /// <summary>
    /// Check every field of the first car
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void PacketLapDataSyntheticFirstCar2019ExpectedValues()
    {
        var car = DecodeCar(0);

        Assert.AreEqual(91.25f, car.LastLapTime, "Incorrect last lap time!");
        Assert.AreEqual(45.5f, car.CurrentLapTime, "Incorrect current lap time!");
        Assert.AreEqual(90.75f, car.BestLapTime, "Incorrect best lap time!");
        Assert.AreEqual(30.25f, car.Sector1Time, "Incorrect sector 1 time!");
        Assert.AreEqual(31.5f, car.Sector2Time, "Incorrect sector 2 time!");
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
        Assert.IsFalse(car.IsEmpty, "Car must not be empty!");
    }

    /// <summary>
    /// Check every field of the last car
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void PacketLapDataSyntheticLastCar2019ExpectedValues()
    {
        var car = DecodeCar(CarCount - 1);

        Assert.AreEqual(101.5f, car.LastLapTime, "Incorrect last lap time!");
        Assert.AreEqual(55.25f, car.CurrentLapTime, "Incorrect current lap time!");
        Assert.AreEqual(100.75f, car.BestLapTime, "Incorrect best lap time!");
        Assert.AreEqual(33.5f, car.Sector1Time, "Incorrect sector 1 time!");
        Assert.AreEqual(34.25f, car.Sector2Time, "Incorrect sector 2 time!");
        Assert.AreEqual(2345.75f, car.LapDistance, "Incorrect lap distance!");
        Assert.AreEqual(6789.5f, car.TotalDistance, "Incorrect total distance!");
        Assert.AreEqual(4.25f, car.SafetyCarDelta, "Incorrect safety car delta!");
        Assert.AreEqual((ushort)20, car.CarPosition, "Incorrect car position!");
        Assert.AreEqual((ushort)8, car.CurrentLapNumber, "Incorrect lap number!");
        Assert.AreEqual(PitStatus.Pitting, car.CurrentPitStatus, "Incorrect pit status!");
        Assert.AreEqual(Sector.Sector3, car.CurrentSector, "Incorrect sector!");
        Assert.IsTrue(car.IsCurrentLapInvalid, "Lap must be invalid!");
        Assert.AreEqual((ushort)6, car.TimePenalties, "Incorrect time penalties!");
        Assert.AreEqual((ushort)18, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual(DriverStatus.OnTrack, car.CurrentDriverStatus, "Incorrect driver status!");
        Assert.AreEqual(ResultStatus.Finished, car.CurrentResultStatus, "Incorrect result status!");
        Assert.IsFalse(car.IsEmpty, "Car must not be empty!");
    }

    #endregion // Methods F1 2019
}