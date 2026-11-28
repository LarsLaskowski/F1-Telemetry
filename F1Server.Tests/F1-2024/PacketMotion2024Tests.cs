using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests;

/// <summary>
/// Class to test motion packet files (F1 2024). The sample packet was recorded during a session,
/// car 9 is the player car driving at speed
/// </summary>
[TestClass]
public class PacketMotion2024Tests
{
    #region Constants

    /// <summary>
    /// Path of the recorded F1 2024 motion sample packet
    /// </summary>
    private const string SampleFile = @"SampleData/F1-2024-Motion.packet";

    /// <summary>
    /// Index of the player car in the sample packet
    /// </summary>
    private const int PlayerCarIndex = 9;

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

        Assert.IsTrue(isFile, "File F1-2024-Motion.packet is missing!");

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

    #region Methods F1 2024

    /// <summary>
    /// Check whether the given file is a motion packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2024IsCorrectPacketType()
    {
        Assert.AreEqual(PacketTypes.Motion, _packetData.PacketHeader?.PacketType, "Packet is not a motion packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2024 packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2024IsCorrectGameVersion()
    {
        Assert.AreEqual((ushort)2024, _packetData.PacketHeader?.GameVersion, "Packet is not a F1 2024 packet!");
    }

    /// <summary>
    /// Check that the header of the sample packet has the F1 2024 header size
    /// </summary>
    [TestMethod]
    public void PacketMotion2024HasExpectedHeaderSize()
    {
        Assert.AreEqual(ConstData.F12024HeaderSize, _packetData.PacketHeader?.HeaderSize, "Wrong header size of the F1 2024 packet!");
    }

    /// <summary>
    /// Check that the complete packet analysis decodes the motion packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2024GetPacketDataReturnsMotionData()
    {
        var packetData = _packetAnalyzer.GetPacketData(_packetData);

        Assert.IsInstanceOfType<MotionData>(packetData, "Motion packets must be decoded into motion data!");
    }

    /// <summary>
    /// Check that the analyzer constructs the F1 2024 motion object with room for all cars
    /// </summary>
    [TestMethod]
    public void PacketMotion2024IsMotionObjectWithAllCars()
    {
        var motion = GetMotion();

        Assert.IsInstanceOfType<Motion2024>(motion, "Motion data is not a F1 2024 object!");
        Assert.HasCount(22, motion.CarMotionData, "F1 2024 motion data must hold 22 cars!");
    }

    /// <summary>
    /// Check the world position of the player car, which is the base for the driver tracker
    /// </summary>
    [TestMethod]
    public void PacketMotion2024PlayerCarExpectedWorldPosition()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-858.07733f, carMotionData.WorldPositionX, Tolerance, "Wrong world position X of the player car!");
        Assert.AreEqual(7.7336f, carMotionData.WorldPositionY, Tolerance, "Wrong world position Y of the player car!");
        Assert.AreEqual(-279.6275f, carMotionData.WorldPositionZ, Tolerance, "Wrong world position Z of the player car!");
    }

    /// <summary>
    /// Check the world velocity of the player car
    /// </summary>
    [TestMethod]
    public void PacketMotion2024PlayerCarExpectedWorldVelocity()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(59.1637f, carMotionData.WorldVelocityX, Tolerance, "Wrong world velocity X of the player car!");
        Assert.AreEqual(-2.96685f, carMotionData.WorldVelocityY, Tolerance, "Wrong world velocity Y of the player car!");
        Assert.AreEqual(36.99934f, carMotionData.WorldVelocityZ, Tolerance, "Wrong world velocity Z of the player car!");
    }

    /// <summary>
    /// Check that the 16-bit direction vectors of the player car are converted into normalised floats
    /// </summary>
    [TestMethod]
    public void PacketMotion2024PlayerCarExpectedNormalisedDirections()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(27815 / 32767.0f, carMotionData.WorldForwardDirX, Tolerance, "Wrong forward direction X of the player car!");
        Assert.AreEqual(17248 / 32767.0f, carMotionData.WorldForwardDirZ, Tolerance, "Wrong forward direction Z of the player car!");
        Assert.AreEqual(-17223 / 32767.0f, carMotionData.WorldRightDirX, Tolerance, "Wrong right direction X of the player car!");
        Assert.AreEqual(27859 / 32767.0f, carMotionData.WorldRightDirZ, Tolerance, "Wrong right direction Z of the player car!");
    }

    /// <summary>
    /// Check the G-force values of the player car, which are floats up to F1 2025
    /// </summary>
    [TestMethod]
    public void PacketMotion2024PlayerCarExpectedGForces()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(0.1928f, carMotionData.GForceLateral, Tolerance, "Wrong lateral G-force of the player car!");
        Assert.AreEqual(-4.05958f, carMotionData.GForceLongitudinal, Tolerance, "Wrong longitudinal G-force of the player car!");
        Assert.AreEqual(-0.76636f, carMotionData.GForceVertical, Tolerance, "Wrong vertical G-force of the player car!");
    }

    /// <summary>
    /// Check the orientation of the player car, which is the last value of each car and therefore verifies the car layout
    /// </summary>
    [TestMethod]
    public void PacketMotion2024PlayerCarExpectedOrientation()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(1.01572f, carMotionData.Yaw, Tolerance, "Wrong yaw of the player car!");
        Assert.AreEqual(0.04805f, carMotionData.Pitch, Tolerance, "Wrong pitch of the player car!");
        Assert.AreEqual(-0.02863f, carMotionData.Roll, Tolerance, "Wrong roll of the player car!");
    }

    /// <summary>
    /// Check the first car, so a wrong start offset shows up immediately
    /// </summary>
    [TestMethod]
    public void PacketMotion2024FirstCarExpectedWorldPosition()
    {
        var carMotionData = GetMotion().CarMotionData[0];

        Assert.AreEqual(523.68011f, carMotionData.WorldPositionX, Tolerance, "Wrong world position X of the first car!");
        Assert.AreEqual(-132.94771f, carMotionData.WorldPositionZ, Tolerance, "Wrong world position Z of the first car!");
        Assert.AreEqual(0.0f, carMotionData.WorldVelocityX, Tolerance, "Wrong world velocity X of the first car!");
    }

    /// <summary>
    /// Check that the unused car slots of the 10 car field stay empty
    /// </summary>
    [TestMethod]
    public void PacketMotion2024UnusedCarSlotsAreEmpty()
    {
        var motion = GetMotion();

        Assert.AreEqual(0.0f, motion.CarMotionData[10].WorldPositionX, "Unused car slot 10 must not contain a position!");
        Assert.AreEqual(0.0f, motion.CarMotionData[21].WorldPositionX, "Unused car slot 21 must not contain a position!");
    }

    #endregion // Methods F1 2024
}