using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Class to test car status packets of F1 2019 with synthetic packets
/// </summary>
[TestClass]
public class PacketCarStatus2019Tests
{
    #region Constants

    /// <summary>
    /// Number of cars of an F1 2019 car status packet
    /// </summary>
    private const int CarCount = 20;

    /// <summary>
    /// Size of one F1 2019 car status record
    /// </summary>
    private const int CarSize = 56;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Writes one car status record in spec field order
    /// </summary>
    /// <param name="writer">Packet writer</param>
    /// <param name="head">Traction control, anti lock brakes, fuel mix, front brake bias and pit limiter status</param>
    /// <param name="fuel">Fuel in tank, fuel capacity and remaining fuel laps</param>
    /// <param name="rpm">Maximum RPM and idle RPM</param>
    /// <param name="body">Maximum gears, DRS allowed, four tyre wear values, actual and visual tyre compound, four tyre damage values, front left, front right and rear wing damage, engine damage, gear box damage and FIA flag</param>
    /// <param name="ers">ERS store energy, harvested MGU-K, harvested MGU-H and deployed energy</param>
    /// <param name="ersDeployMode">ERS deploy mode</param>
    private static void WriteCar(SyntheticPacketWriter writer, byte[] head, float[] fuel, ushort[] rpm, byte[] body, float[] ers, byte ersDeployMode)
    {
        foreach (var value in head)
        {
            writer.WriteByte(value);
        }

        foreach (var value in fuel)
        {
            writer.WriteFloat(value);
        }

        writer.WriteUInt16(rpm[0]);
        writer.WriteUInt16(rpm[1]);

        foreach (var value in body)
        {
            writer.WriteByte(value);
        }

        writer.WriteFloat(ers[0]);
        writer.WriteByte(ersDeployMode);
        writer.WriteFloat(ers[1]);
        writer.WriteFloat(ers[2]);
        writer.WriteFloat(ers[3]);
    }

    /// <summary>
    /// Decodes a synthetic packet whose first and last car carry distinct values and returns the status of one car
    /// </summary>
    /// <param name="carIndex">Index of the car</param>
    /// <returns>Decoded car status</returns>
    private static CarStatusData2019 DecodeCar(int carIndex)
    {
        var writer = new SyntheticPacketWriter(2019, ConstData.F12019HeaderSize, ConstData.F12019CarStatusSize);

        WriteCar(writer,
                 [2, 1, 3, 58, 0],
                 [45.5f, 110.25f, 12.75f],
                 [13500, 4500],
                 [8, 1, 11, 12, 13, 14, 18, 17, 21, 22, 23, 24, 31, 32, 33, 34, 35, 3],
                 [3500000.5f, 1500000.25f, 750000.75f, 2250000.5f],
                 2);

        writer.MoveTo((CarCount - 1) * CarSize);

        WriteCar(writer,
                 [1, 0, 2, 61, 1],
                 [33.75f, 100.5f, 9.25f],
                 [12500, 3500],
                 [7, 255, 41, 42, 43, 44, 20, 16, 51, 52, 53, 54, 61, 62, 63, 64, 65, 255],
                 [2500000.25f, 1250000.5f, 625000.25f, 1875000.75f],
                 4);

        var carStatus = new PacketAnalyzer().GetCarStatus(writer.CreatePacketHeader(), writer.Content);

        if (carStatus is CarStatus data && data.PacketData is ICarStatus2019 status && status.CarStatusData.Length == CarCount && status.CarStatusData[carIndex] is CarStatusData2019 car)
        {
            return car;
        }

        Assert.Fail("Synthetic F1 2019 car status packet did not produce 20 F1 2019 car status records!");

        return new CarStatusData2019();
    }

    #endregion // Static methods

    #region Methods F1 2019

    /// <summary>
    /// Check every field of the first car
    /// </summary>
    [TestMethod]
    [TestCategory("AC9")]
    public void PacketCarStatusSyntheticFirstCar2019ExpectedValues()
    {
        var car = DecodeCar(0);

        Assert.AreEqual((ushort)2, car.TractionControl, "Incorrect traction control!");
        Assert.AreEqual((ushort)1, car.AntiLockBrakes, "Incorrect anti lock brakes!");
        Assert.AreEqual((ushort)3, car.FuelMix, "Incorrect fuel mix!");
        Assert.AreEqual((ushort)58, car.FrontBrakeBias, "Incorrect front brake bias!");
        Assert.AreEqual((ushort)0, car.PitLimiterStatus, "Incorrect pit limiter status!");
        Assert.AreEqual(45.5f, car.FuelInTank, "Incorrect fuel in tank!");
        Assert.AreEqual(110.25f, car.FuelCapacity, "Incorrect fuel capacity!");
        Assert.AreEqual(12.75f, car.FuelRemainingLaps, "Incorrect remaining fuel laps!");
        Assert.AreEqual(13500u, car.MaxRPM, "Incorrect maximum RPM!");
        Assert.AreEqual(4500u, car.IdleRPM, "Incorrect idle RPM!");
        Assert.AreEqual((ushort)8, car.MaxGears, "Incorrect maximum gears!");
        Assert.AreEqual((short)1, car.DRSAllowed, "Incorrect DRS allowed!");
        Assert.AreSequenceEqual(new ushort[] { 11, 12, 13, 14 }, car.TyresWear, "Incorrect tyre wear!");
        Assert.AreEqual((ushort)18, car.ActualTyreCompound, "Incorrect actual tyre compound!");
        Assert.AreEqual(VisualTyreCompound.Medium, car.VisualTyreCompound, "Incorrect visual tyre compound!");
        Assert.AreSequenceEqual(new ushort[] { 21, 22, 23, 24 }, car.TyreDamage, "Incorrect tyre damage!");
        Assert.AreEqual((ushort)31, car.FrontLeftWingDamage, "Incorrect front left wing damage!");
        Assert.AreEqual((ushort)32, car.FrontRightWingDamage, "Incorrect front right wing damage!");
        Assert.AreEqual((ushort)33, car.RearWingDamage, "Incorrect rear wing damage!");
        Assert.AreEqual((ushort)34, car.EngineDamage, "Incorrect engine damage!");
        Assert.AreEqual((ushort)35, car.GearBoxDamage, "Incorrect gear box damage!");
        Assert.AreEqual(VehicleFiaFlagColor.Yellow, car.FiaFlags, "Incorrect FIA flag!");
        Assert.AreEqual(3500000.5f, car.ERSStoreEnergy, "Incorrect ERS store energy!");
        Assert.AreEqual((ushort)2, car.ERSDeployMode, "Incorrect ERS deploy mode!");
        Assert.AreEqual(1500000.25f, car.ERSHarvestedThisLapMGUK, "Incorrect ERS harvested by MGU-K!");
        Assert.AreEqual(750000.75f, car.ERSHarvestedThisLapMGUH, "Incorrect ERS harvested by MGU-H!");
        Assert.AreEqual(2250000.5f, car.ERSDeployedThisLap, "Incorrect ERS deployed energy!");
    }

    /// <summary>
    /// Check every field of the last car
    /// </summary>
    [TestMethod]
    [TestCategory("AC9")]
    public void PacketCarStatusSyntheticLastCar2019ExpectedValues()
    {
        var car = DecodeCar(CarCount - 1);

        Assert.AreEqual((ushort)1, car.TractionControl, "Incorrect traction control!");
        Assert.AreEqual((ushort)0, car.AntiLockBrakes, "Incorrect anti lock brakes!");
        Assert.AreEqual((ushort)2, car.FuelMix, "Incorrect fuel mix!");
        Assert.AreEqual((ushort)61, car.FrontBrakeBias, "Incorrect front brake bias!");
        Assert.AreEqual((ushort)1, car.PitLimiterStatus, "Incorrect pit limiter status!");
        Assert.AreEqual(33.75f, car.FuelInTank, "Incorrect fuel in tank!");
        Assert.AreEqual(100.5f, car.FuelCapacity, "Incorrect fuel capacity!");
        Assert.AreEqual(9.25f, car.FuelRemainingLaps, "Incorrect remaining fuel laps!");
        Assert.AreEqual(12500u, car.MaxRPM, "Incorrect maximum RPM!");
        Assert.AreEqual(3500u, car.IdleRPM, "Incorrect idle RPM!");
        Assert.AreEqual((ushort)7, car.MaxGears, "Incorrect maximum gears!");
        Assert.AreEqual((short)-1, car.DRSAllowed, "Incorrect DRS allowed!");
        Assert.AreSequenceEqual(new ushort[] { 41, 42, 43, 44 }, car.TyresWear, "Incorrect tyre wear!");
        Assert.AreEqual((ushort)20, car.ActualTyreCompound, "Incorrect actual tyre compound!");
        Assert.AreEqual(VisualTyreCompound.Soft, car.VisualTyreCompound, "Incorrect visual tyre compound!");
        Assert.AreSequenceEqual(new ushort[] { 51, 52, 53, 54 }, car.TyreDamage, "Incorrect tyre damage!");
        Assert.AreEqual((ushort)61, car.FrontLeftWingDamage, "Incorrect front left wing damage!");
        Assert.AreEqual((ushort)62, car.FrontRightWingDamage, "Incorrect front right wing damage!");
        Assert.AreEqual((ushort)63, car.RearWingDamage, "Incorrect rear wing damage!");
        Assert.AreEqual((ushort)64, car.EngineDamage, "Incorrect engine damage!");
        Assert.AreEqual((ushort)65, car.GearBoxDamage, "Incorrect gear box damage!");
        Assert.AreEqual(VehicleFiaFlagColor.Unknown, car.FiaFlags, "Incorrect FIA flag!");
        Assert.AreEqual(2500000.25f, car.ERSStoreEnergy, "Incorrect ERS store energy!");
        Assert.AreEqual((ushort)4, car.ERSDeployMode, "Incorrect ERS deploy mode!");
        Assert.AreEqual(1250000.5f, car.ERSHarvestedThisLapMGUK, "Incorrect ERS harvested by MGU-K!");
        Assert.AreEqual(625000.25f, car.ERSHarvestedThisLapMGUH, "Incorrect ERS harvested by MGU-H!");
        Assert.AreEqual(1875000.75f, car.ERSDeployedThisLap, "Incorrect ERS deployed energy!");
    }

    #endregion // Methods F1 2019
}