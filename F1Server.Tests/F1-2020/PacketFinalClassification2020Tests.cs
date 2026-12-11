using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Class to test final classification packets of F1 2020 with synthetic packets
/// </summary>
[TestClass]
public class PacketFinalClassification2020Tests
{
    #region Constants

    /// <summary>
    /// Number of cars of an F1 2020 final classification packet
    /// </summary>
    private const int CarCount = 22;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Writes one final classification record in spec field order
    /// </summary>
    /// <param name="writer">Packet writer</param>
    /// <param name="head">Position, laps completed, grid position, points, pit stops and result status</param>
    /// <param name="bestLapTime">Best lap time in seconds</param>
    /// <param name="totalRaceTime">Total race time in seconds</param>
    /// <param name="penalties">Penalties time, number of penalties and number of tyre stints</param>
    /// <param name="tyreStints">Eight actual tyre compounds followed by eight visual tyre compounds</param>
    private static void WriteCar(SyntheticPacketWriter writer, byte[] head, float bestLapTime, double totalRaceTime, byte[] penalties, byte[] tyreStints)
    {
        foreach (var value in head)
        {
            writer.WriteByte(value);
        }

        writer.WriteFloat(bestLapTime);
        writer.WriteDouble(totalRaceTime);

        foreach (var value in penalties)
        {
            writer.WriteByte(value);
        }

        foreach (var value in tyreStints)
        {
            writer.WriteByte(value);
        }
    }

    /// <summary>
    /// Decodes a synthetic packet whose first and last car carry distinct values
    /// </summary>
    /// <returns>Decoded final classification</returns>
    private static IFinalClassificationData Decode()
    {
        var writer = new SyntheticPacketWriter(2020, ConstData.F12020HeaderSize, ConstData.F12020FinalClassificationSize);

        writer.WriteByte(CarCount);

        WriteCar(writer,
                 [1, 57, 3, 25, 2, 3],
                 85.5f,
                 5400.25,
                 [5, 2, 3],
                 [11, 12, 13, 14, 15, 16, 17, 18, 21, 22, 23, 24, 25, 26, 27, 28]);

        writer.MoveTo(1 + ((CarCount - 1) * ConstData.F12020FinalClassificationCarSize));

        WriteCar(writer,
                 [22, 54, 21, 1, 4, 2],
                 91.25f,
                 5450.75,
                 [10, 3, 5],
                 [31, 32, 33, 34, 35, 36, 37, 38, 41, 42, 43, 44, 45, 46, 47, 48]);

        var finalClassification = new PacketAnalyzer().GetFinalClassificationData(writer.CreatePacketHeader(), writer.Content);

        if (finalClassification is FinalClassificationData data && data.PacketData is IFinalClassificationData classification && classification.FinalClassifications.Length == CarCount)
        {
            return classification;
        }

        Assert.Fail("Synthetic F1 2020 final classification packet did not produce 22 records!");

        return new FinalClassificationData2020();
    }

    /// <summary>
    /// Decodes the synthetic packet and returns one car
    /// </summary>
    /// <param name="carIndex">Index of the car</param>
    /// <returns>Decoded car</returns>
    private static FinalClassificationCarData2020 DecodeCar(int carIndex)
    {
        if (Decode().FinalClassifications[carIndex] is FinalClassificationCarData2020 car)
        {
            return car;
        }

        Assert.Fail("Synthetic F1 2020 final classification packet did not produce an F1 2020 record!");

        return new FinalClassificationCarData2020();
    }

    #endregion // Static methods

    #region Methods F1 2020

    /// <summary>
    /// Check the number of cars and every field of the first car
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void PacketFinalClassificationSyntheticFirstCar2020ExpectedValues()
    {
        var classification = Decode();
        var car = DecodeCar(0);

        Assert.AreEqual((ushort)CarCount, classification.NumberOfCars, "Incorrect number of cars!");
        Assert.AreEqual((ushort)1, car.Position, "Incorrect position!");
        Assert.AreEqual((ushort)57, car.LapsCompleted, "Incorrect laps completed!");
        Assert.AreEqual((ushort)3, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual((ushort)25, car.Points, "Incorrect points!");
        Assert.AreEqual((ushort)2, car.PitStops, "Incorrect pit stops!");
        Assert.AreEqual(ResultStatus.Finished, car.ResultStatus, "Incorrect result status!");
        Assert.AreEqual(85500u, car.BestLapTimeInMs, "Incorrect best lap time!");
        Assert.AreEqual(5400.25, car.TotalRaceTime, "Incorrect total race time!");
        Assert.AreEqual((ushort)5, car.PenaltiesTime, "Incorrect penalties time!");
        Assert.AreEqual((ushort)2, car.NumPenalties, "Incorrect number of penalties!");
        Assert.AreEqual((ushort)3, car.NumTyreStints, "Incorrect number of tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 11, 12, 13, 14, 15, 16, 17, 18 }, car.TyreStintsActual, "Incorrect actual tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 21, 22, 23, 24, 25, 26, 27, 28 }, car.TyreStintsVisual, "Incorrect visual tyre stints!");
    }

    /// <summary>
    /// Check the number of cars and every field of the last car
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void PacketFinalClassificationSyntheticLastCar2020ExpectedValues()
    {
        var classification = Decode();
        var car = DecodeCar(CarCount - 1);

        Assert.AreEqual((ushort)CarCount, classification.NumberOfCars, "Incorrect number of cars!");
        Assert.AreEqual((ushort)22, car.Position, "Incorrect position!");
        Assert.AreEqual((ushort)54, car.LapsCompleted, "Incorrect laps completed!");
        Assert.AreEqual((ushort)21, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual((ushort)1, car.Points, "Incorrect points!");
        Assert.AreEqual((ushort)4, car.PitStops, "Incorrect pit stops!");

        // Raw values 4-6 are decoded with the F1 2021 table: #777
        Assert.AreEqual(ResultStatus.Active, car.ResultStatus, "Incorrect result status!");
        Assert.AreEqual(91250u, car.BestLapTimeInMs, "Incorrect best lap time!");
        Assert.AreEqual(5450.75, car.TotalRaceTime, "Incorrect total race time!");
        Assert.AreEqual((ushort)10, car.PenaltiesTime, "Incorrect penalties time!");
        Assert.AreEqual((ushort)3, car.NumPenalties, "Incorrect number of penalties!");
        Assert.AreEqual((ushort)5, car.NumTyreStints, "Incorrect number of tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 31, 32, 33, 34, 35, 36, 37, 38 }, car.TyreStintsActual, "Incorrect actual tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 41, 42, 43, 44, 45, 46, 47, 48 }, car.TyreStintsVisual, "Incorrect visual tyre stints!");
    }

    #endregion // Methods F1 2020
}