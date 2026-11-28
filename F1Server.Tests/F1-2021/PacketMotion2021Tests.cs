using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests;

/// <summary>
/// Class to test motion packet files (F1 2021). The sample packet was recorded during a race,
/// car 19 is the player car driving at speed
/// </summary>
[TestClass]
public class PacketMotion2021Tests
{
    #region Constants

    /// <summary>
    /// Path of the recorded F1 2021 motion sample packet
    /// </summary>
    private const string SampleFile = @"SampleData/F1-2021-Motion.packet";

    /// <summary>
    /// Index of the player car in the sample packet
    /// </summary>
    private const int PlayerCarIndex = 19;

    /// <summary>
    /// Allowed deviation when comparing float values
    /// </summary>
    private const float Tolerance = 0.0001f;

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Analyzer used by all tests of this class
    /// </summary>
    private static PacketAnalyzer _packetAnalyzer;

    /// <summary>
    /// Received packet data of the sample packet
    /// </summary>
    private static ReceivedPacketData _packetData;

    #endregion // Fields

    #region Initializer/Cleanup

    /// <summary>
    /// Class initializer
    /// </summary>
    /// <param name="testContext">Context</param>
    [ClassInitialize]
    public static void PacketMotionInit(TestContext testContext)
    {
        var isFile = File.Exists(SampleFile);

        Assert.IsTrue(isFile, "File F1-2021-Motion.packet is missing!");

        _packetAnalyzer = new PacketAnalyzer();

        _packetData = new ReceivedPacketData();

        _packetData.SetRawData(File.ReadAllBytes(SampleFile));

        Assert.IsNotNull(_packetData.PacketHeader, "Initialize of motion packets failed!");
    }

    #endregion // Initializer/Cleanup

    #region Static methods

    /// <summary>
    /// Reads the motion data of the sample packet
    /// </summary>
    /// <returns>Motion data of the sample packet</returns>
    private static IMotionBase GetMotion()
    {
        var packetHeader = _packetData.PacketHeader;

        Assert.IsNotNull(packetHeader, "Sample packet has no header!");

        var motionData = _packetAnalyzer.GetMotionData(packetHeader, File.ReadAllBytes(SampleFile));

        Assert.IsInstanceOfType<MotionData>(motionData, "Packet was not transformed into motion data!");

        var packetData = ((MotionData)motionData).PacketData;

        Assert.IsNotNull(packetData, "Motion packet contains no data!");

        return packetData;
    }

    #endregion // Static methods

    #region Methods F1 2021

    /// <summary>
    /// Check whether the given file is a motion packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2021IsCorrectPacketType()
    {
        Assert.AreEqual(PacketTypes.Motion, _packetData.PacketHeader?.PacketType, "Packet is not a motion packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2021 packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2021IsCorrectGameVersion()
    {
        Assert.AreEqual((ushort)2021, _packetData.PacketHeader?.GameVersion, "Packet is not a F1 2021 packet!");
    }

    /// <summary>
    /// Check that the header of the sample packet has the F1 2021 header size
    /// </summary>
    [TestMethod]
    public void PacketMotion2021HasExpectedHeaderSize()
    {
        Assert.AreEqual(ConstData.F12021HeaderSize, _packetData.PacketHeader?.HeaderSize, "Wrong header size of the F1 2021 packet!");
    }

    /// <summary>
    /// Check that the complete packet analysis decodes the motion packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2021GetPacketDataReturnsMotionData()
    {
        var packetData = _packetAnalyzer.GetPacketData(_packetData);

        Assert.IsInstanceOfType<MotionData>(packetData, "Motion packets must be decoded into motion data!");
    }

    /// <summary>
    /// Check that the analyzer constructs the F1 2021 motion object with room for all cars
    /// </summary>
    [TestMethod]
    public void PacketMotion2021IsMotionObjectWithAllCars()
    {
        var motion = GetMotion();

        Assert.IsInstanceOfType<Motion2021>(motion, "Motion data is not a F1 2021 object!");
        Assert.HasCount(22, motion.CarMotionData, "F1 2021 motion data must hold 22 cars!");
    }

    /// <summary>
    /// Check the world position of the player car, which is the base for the driver tracker
    /// </summary>
    [TestMethod]
    public void PacketMotion2021PlayerCarExpectedWorldPosition()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-229.50522f, carMotionData.WorldPositionX, Tolerance, "Wrong world position X of the player car!");
        Assert.AreEqual(-3.9261f, carMotionData.WorldPositionY, Tolerance, "Wrong world position Y of the player car!");
        Assert.AreEqual(-703.61511f, carMotionData.WorldPositionZ, Tolerance, "Wrong world position Z of the player car!");
    }

    /// <summary>
    /// Check the world velocity of the player car
    /// </summary>
    [TestMethod]
    public void PacketMotion2021PlayerCarExpectedWorldVelocity()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(76.54473f, carMotionData.WorldVelocityX, Tolerance, "Wrong world velocity X of the player car!");
        Assert.AreEqual(0.41209f, carMotionData.WorldVelocityY, Tolerance, "Wrong world velocity Y of the player car!");
        Assert.AreEqual(-15.75754f, carMotionData.WorldVelocityZ, Tolerance, "Wrong world velocity Z of the player car!");
    }

    /// <summary>
    /// Check that the 16-bit direction vectors of the player car are converted into normalised floats
    /// </summary>
    [TestMethod]
    public void PacketMotion2021PlayerCarExpectedNormalisedDirections()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(32126 / 32767.0f, carMotionData.WorldForwardDirX, Tolerance, "Wrong forward direction X of the player car!");
        Assert.AreEqual(-6444 / 32767.0f, carMotionData.WorldForwardDirZ, Tolerance, "Wrong forward direction Z of the player car!");
        Assert.AreEqual(6440 / 32767.0f, carMotionData.WorldRightDirX, Tolerance, "Wrong right direction X of the player car!");
        Assert.AreEqual(32118 / 32767.0f, carMotionData.WorldRightDirZ, Tolerance, "Wrong right direction Z of the player car!");
    }

    /// <summary>
    /// Check the G-force values of the player car, which are floats up to F1 2025
    /// </summary>
    [TestMethod]
    public void PacketMotion2021PlayerCarExpectedGForces()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-1.04814f, carMotionData.GForceLateral, Tolerance, "Wrong lateral G-force of the player car!");
        Assert.AreEqual(0.2664f, carMotionData.GForceLongitudinal, Tolerance, "Wrong longitudinal G-force of the player car!");
        Assert.AreEqual(0.44003f, carMotionData.GForceVertical, Tolerance, "Wrong vertical G-force of the player car!");
    }

    /// <summary>
    /// Check the orientation of the player car, which is the last value of each car and therefore verifies the car layout
    /// </summary>
    [TestMethod]
    public void PacketMotion2021PlayerCarExpectedOrientation()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(1.76864f, carMotionData.Yaw, Tolerance, "Wrong yaw of the player car!");
        Assert.AreEqual(-0.00772f, carMotionData.Pitch, Tolerance, "Wrong pitch of the player car!");
        Assert.AreEqual(-0.02345f, carMotionData.Roll, Tolerance, "Wrong roll of the player car!");
    }

    /// <summary>
    /// Check the first car, so a wrong start offset shows up immediately
    /// </summary>
    [TestMethod]
    public void PacketMotion2021FirstCarExpectedWorldPosition()
    {
        var carMotionData = GetMotion().CarMotionData[0];

        Assert.AreEqual(-413.40967f, carMotionData.WorldPositionX, Tolerance, "Wrong world position X of the first car!");
        Assert.AreEqual(-557.90802f, carMotionData.WorldPositionZ, Tolerance, "Wrong world position Z of the first car!");
        Assert.AreEqual(29.18217f, carMotionData.WorldVelocityX, Tolerance, "Wrong world velocity X of the first car!");
    }

    /// <summary>
    /// Check the additional player car data, which is only part of the motion packet up to F1 2022 and is read
    /// behind the motion data of all cars
    /// </summary>
    [TestMethod]
    public void PacketMotion2021ExpectedPlayerCarData()
    {
        var motion = GetMotion();

        Assert.IsInstanceOfType<IMotion2021>(motion, "F1 2021 motion data must contain the additional player car data!");

        var playerCarData = (IMotion2021)motion;

        Assert.AreEqual(9.82126f, playerCarData.SuspensionPosition.RearLeft, Tolerance, "Wrong rear left suspension position!");
        Assert.AreEqual(78.0672f, playerCarData.WheelSpeed.FrontRight, Tolerance, "Wrong front right wheel speed!");
        Assert.AreEqual(78.1498f, playerCarData.LocalVelocityZ, Tolerance, "Wrong local velocity Z!");
        Assert.AreEqual(0.00585f, playerCarData.FrontWheelsAngle, Tolerance, "Wrong front wheels angle!");
    }

    /// <summary>
    /// Check that the unused car slots of the 20 car field stay empty
    /// </summary>
    [TestMethod]
    public void PacketMotion2021UnusedCarSlotsAreEmpty()
    {
        var motion = GetMotion();

        Assert.AreEqual(0.0f, motion.CarMotionData[20].WorldPositionX, "Unused car slot 20 must not contain a position!");
        Assert.AreEqual(0.0f, motion.CarMotionData[21].WorldPositionX, "Unused car slot 21 must not contain a position!");
    }

    #endregion // Methods F1 2021
}