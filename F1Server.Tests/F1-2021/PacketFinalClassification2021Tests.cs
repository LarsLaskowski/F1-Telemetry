using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests;

/// <summary>
/// Class to test final classification packet files
/// </summary>
[TestClass]
public class PacketFinalClassification2021Tests
{
    #region Fields

    private static PacketAnalyzer _packetAnalyzer = null!;
    private static ReceivedPacketData _packetData = null!;
    private static byte[] _packetContent = null!;

    #endregion // Fields

    #region Initializer/Cleanup

    /// <summary>
    /// Class initializer
    /// </summary>
    /// <param name="testContext">Context</param>
    [ClassInitialize]
    public static void PacketFinalClassificationInit(TestContext testContext)
    {
        var is2021File = File.Exists(@"SampleData/F1-2021-FinalClassification.packet");

        if (is2021File)
        {
            _packetAnalyzer = new PacketAnalyzer();

            _packetContent = File.ReadAllBytes(@"SampleData/F1-2021-FinalClassification.packet");

            _packetData = new ReceivedPacketData();

            _packetData.SetRawData(_packetContent);

            var isCorrect = _packetData.PacketHeader != null;

            Assert.IsTrue(isCorrect, "Initialize of final classification packets failed!");
        }
        else
        {
            Assert.IsTrue(is2021File, "File F1-2021-FinalClassification.packet is missing!");
        }
    }

    #endregion // Initializer/Cleanup

    #region Static methods

    /// <summary>
    /// Decodes the recorded packet and returns one car together with the number of cars
    /// </summary>
    /// <param name="carIndex">Index of the car, or -1 for the last classified car</param>
    /// <returns>Number of cars and the decoded car</returns>
    private static (ushort NumberOfCars, FinalClassificationCarData2021 Car) DecodeCar(int carIndex)
    {
        var finalClassification = _packetAnalyzer.GetFinalClassificationData(_packetData.PacketHeader!, _packetContent);

        if (finalClassification is FinalClassificationData data && data.PacketData is IFinalClassificationData classification)
        {
            var index = carIndex < 0 ? classification.NumberOfCars - 1 : carIndex;

            if (classification.FinalClassifications[index] is FinalClassificationCarData2021 car)
            {
                return (classification.NumberOfCars, car);
            }
        }

        Assert.Fail("Recorded F1 2021 packet did not produce an F1 2021 final classification!");

        return (0, new FinalClassificationCarData2021());
    }

    #endregion // Static methods

    #region Methods F1 2021

    /// <summary>
    /// Check whether the given file is a final classification packet
    /// </summary>
    [TestMethod]
    public void PacketFinalClassificationCheck2021IsCorrectPacketType()
    {
        var isCorrect = _packetData.PacketHeader?.PacketType == PacketTypes.FinalClassification;

        Assert.IsTrue(isCorrect, "Packet is not a final classification packet!");
    }

    /// <summary>
    /// Check whether the analyzer construct the correct class object
    /// </summary>
    [TestMethod]
    public void PacketFinalClassificationCheck2021IsFinalClassificationObject()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");
        Assert.IsTrue(_packetContent?.Length >= ConstData.F12021FinalClassificationSize + ConstData.F12021HeaderSize, "Packet content too short!");

        var isCorrect = false;
        var finalClassification = _packetAnalyzer.GetFinalClassificationData(_packetData.PacketHeader, _packetContent);

        if (finalClassification is FinalClassificationData finalClassificationData)
        {
            isCorrect = finalClassificationData.PacketData is not null;
        }

        Assert.IsTrue(isCorrect, "Packet is not a final classification packet");
    }

    /// <summary>
    /// Check the number of cars and every field of the first car, the expected values are the bytes of the recorded
    /// packet read by the spec offsets
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void PacketFinalClassificationFirstCar2021ExpectedValues()
    {
        var (numberOfCars, car) = DecodeCar(0);

        Assert.AreEqual((ushort)15, numberOfCars, "Incorrect number of cars!");
        Assert.AreEqual((ushort)2, car.Position, "Incorrect position!");
        Assert.AreEqual((ushort)1, car.LapsCompleted, "Incorrect laps completed!");
        Assert.AreEqual((ushort)0, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual((ushort)6, car.Points, "Incorrect points!");
        Assert.AreEqual((ushort)0, car.PitStops, "Incorrect pit stops!");
        Assert.AreEqual(ResultStatus.Finished, car.ResultStatus, "Incorrect result status!");
        Assert.AreEqual(70855u, car.BestLapTimeInMs, "Incorrect best lap time!");
        Assert.AreEqual(126.4102554321289, car.TotalRaceTime, "Incorrect total race time!");
        Assert.AreEqual((ushort)0, car.PenaltiesTime, "Incorrect penalties time!");
        Assert.AreEqual((ushort)0, car.NumPenalties, "Incorrect number of penalties!");
        Assert.AreEqual((ushort)1, car.NumTyreStints, "Incorrect number of tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 17, 0, 0, 0, 0, 0, 0, 0 }, car.TyreStintsActual, "Incorrect actual tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 16, 0, 0, 0, 0, 0, 0, 0 }, car.TyreStintsVisual, "Incorrect visual tyre stints!");
    }

    /// <summary>
    /// Check the number of cars and every field of the last classified car, the expected values are the bytes of the
    /// recorded packet read by the spec offsets
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void PacketFinalClassificationLastCar2021ExpectedValues()
    {
        var (numberOfCars, car) = DecodeCar(-1);

        Assert.AreEqual((ushort)15, numberOfCars, "Incorrect number of cars!");
        Assert.AreEqual((ushort)1, car.Position, "Incorrect position!");
        Assert.AreEqual((ushort)1, car.LapsCompleted, "Incorrect laps completed!");
        Assert.AreEqual((ushort)0, car.GridPosition, "Incorrect grid position!");
        Assert.AreEqual((ushort)26, car.Points, "Incorrect points!");
        Assert.AreEqual((ushort)0, car.PitStops, "Incorrect pit stops!");
        Assert.AreEqual(ResultStatus.Finished, car.ResultStatus, "Incorrect result status!");
        Assert.AreEqual(69428u, car.BestLapTimeInMs, "Incorrect best lap time!");
        Assert.AreEqual(0.0, car.TotalRaceTime, "Incorrect total race time!");
        Assert.AreEqual((ushort)0, car.PenaltiesTime, "Incorrect penalties time!");
        Assert.AreEqual((ushort)0, car.NumPenalties, "Incorrect number of penalties!");
        Assert.AreEqual((ushort)1, car.NumTyreStints, "Incorrect number of tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 17, 0, 0, 0, 0, 0, 0, 0 }, car.TyreStintsActual, "Incorrect actual tyre stints!");
        Assert.AreSequenceEqual(new ushort[] { 16, 0, 0, 0, 0, 0, 0, 0 }, car.TyreStintsVisual, "Incorrect visual tyre stints!");
    }

    #endregion // Methods F1 2021
}