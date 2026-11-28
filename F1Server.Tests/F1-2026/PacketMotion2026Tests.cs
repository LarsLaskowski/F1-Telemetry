using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests;

/// <summary>
/// Class to test motion packet files (F1 2026). The sample packet was recorded during a practice session,
/// car 21 is the player car driving at speed and car 0 stands in its garage
/// </summary>
[TestClass]
public class PacketMotion2026Tests
{
    #region Constants

    /// <summary>
    /// Path of the recorded F1 2026 motion sample packet
    /// </summary>
    private const string SampleFile = @"SampleData/F1-2026-Motion.packet";

    /// <summary>
    /// Index of the player car in the sample packet
    /// </summary>
    private const int PlayerCarIndex = 21;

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

        Assert.IsTrue(isFile, "File F1-2026-Motion.packet is missing!");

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

    #region Methods F1 2026

    /// <summary>
    /// Check whether the given file is a motion packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2026IsCorrectPacketType()
    {
        Assert.AreEqual(PacketTypes.Motion, _packetData.PacketHeader?.PacketType, "Packet is not a motion packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2026 packet
    /// </summary>
    [TestMethod]
    public void PacketMotion2026IsCorrectGameVersion()
    {
        Assert.AreEqual((ushort)2026, _packetData.PacketHeader?.GameVersion, "Packet is not a F1 2026 packet!");
    }

    /// <summary>
    /// Check that the complete packet analysis no longer maps motion packets to unknown data
    /// </summary>
    [TestMethod]
    public void PacketMotion2026GetPacketDataReturnsMotionData()
    {
        var packetData = _packetAnalyzer.GetPacketData(_packetData);

        Assert.IsInstanceOfType<MotionData>(packetData, "Motion packets must be decoded into motion data!");
    }

    /// <summary>
    /// Check that the analyzer constructs the F1 2026 motion object with room for all 24 cars
    /// </summary>
    [TestMethod]
    public void PacketMotion2026IsMotionObjectWithAllCars()
    {
        var motion = GetMotion();

        Assert.IsInstanceOfType<Motion2026>(motion, "Motion data is not a F1 2026 object!");
        Assert.HasCount(ConstData.F12026MaxCars, motion.CarMotionData, "F1 2026 motion data must hold 24 cars!");
    }

    /// <summary>
    /// Check the world position of the player car, which is the base for the driver tracker
    /// </summary>
    [TestMethod]
    public void PacketMotion2026PlayerCarExpectedWorldPosition()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-661.2995f, carMotionData.WorldPositionX, Tolerance, "Wrong world position X of the player car!");
        Assert.AreEqual(2.73605f, carMotionData.WorldPositionY, Tolerance, "Wrong world position Y of the player car!");
        Assert.AreEqual(-255.28392f, carMotionData.WorldPositionZ, Tolerance, "Wrong world position Z of the player car!");
    }

    /// <summary>
    /// Check the world velocity of the player car
    /// </summary>
    [TestMethod]
    public void PacketMotion2026PlayerCarExpectedWorldVelocity()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-51.98259f, carMotionData.WorldVelocityX, Tolerance, "Wrong world velocity X of the player car!");
        Assert.AreEqual(-0.336705f, carMotionData.WorldVelocityY, Tolerance, "Wrong world velocity Y of the player car!");
        Assert.AreEqual(-72.58427f, carMotionData.WorldVelocityZ, Tolerance, "Wrong world velocity Z of the player car!");
    }

    /// <summary>
    /// Check that the 16-bit direction vectors of the player car are converted into normalised floats
    /// </summary>
    [TestMethod]
    public void PacketMotion2026PlayerCarExpectedNormalisedDirections()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-18828 / 32767.0f, carMotionData.WorldForwardDirX, Tolerance, "Wrong forward direction X of the player car!");
        Assert.AreEqual(-26816 / 32767.0f, carMotionData.WorldForwardDirZ, Tolerance, "Wrong forward direction Z of the player car!");
        Assert.AreEqual(26808 / 32767.0f, carMotionData.WorldRightDirX, Tolerance, "Wrong right direction X of the player car!");
        Assert.AreEqual(-18827 / 32767.0f, carMotionData.WorldRightDirZ, Tolerance, "Wrong right direction Z of the player car!");
    }

    /// <summary>
    /// Check that the quantised F1 2026 G-force values of the player car are converted into G
    /// </summary>
    [TestMethod]
    public void PacketMotion2026PlayerCarExpectedQuantisedGForces()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-0.948f, carMotionData.GForceLateral, Tolerance, "Wrong lateral G-force of the player car!");
        Assert.AreEqual(0.282f, carMotionData.GForceLongitudinal, Tolerance, "Wrong longitudinal G-force of the player car!");
        Assert.AreEqual(-0.245f, carMotionData.GForceVertical, Tolerance, "Wrong vertical G-force of the player car!");
    }

    /// <summary>
    /// Check the orientation of the player car, which is read behind the quantised G-force values and
    /// therefore verifies the shorter F1 2026 car layout
    /// </summary>
    [TestMethod]
    public void PacketMotion2026PlayerCarExpectedOrientation()
    {
        var carMotionData = GetMotion().CarMotionData[PlayerCarIndex];

        Assert.AreEqual(-2.529452f, carMotionData.Yaw, Tolerance, "Wrong yaw of the player car!");
        Assert.AreEqual(0.005675f, carMotionData.Pitch, Tolerance, "Wrong pitch of the player car!");
        Assert.AreEqual(-0.022036f, carMotionData.Roll, Tolerance, "Wrong roll of the player car!");
    }

    /// <summary>
    /// Check the first car, which stands in its garage, so a wrong start offset shows up immediately
    /// </summary>
    [TestMethod]
    public void PacketMotion2026FirstCarExpectedWorldPosition()
    {
        var carMotionData = GetMotion().CarMotionData[0];

        Assert.AreEqual(33.474934f, carMotionData.WorldPositionX, Tolerance, "Wrong world position X of the first car!");
        Assert.AreEqual(562.3769f, carMotionData.WorldPositionZ, Tolerance, "Wrong world position Z of the first car!");
        Assert.AreEqual(0.0f, carMotionData.WorldVelocityX, Tolerance, "The first car stands in its garage and must not move!");
    }

    /// <summary>
    /// Check that the two unused car slots of the 22 car field stay empty
    /// </summary>
    [TestMethod]
    public void PacketMotion2026UnusedCarSlotsAreEmpty()
    {
        var motion = GetMotion();

        Assert.AreEqual(0.0f, motion.CarMotionData[22].WorldPositionX, "Unused car slot 22 must not contain a position!");
        Assert.AreEqual(0.0f, motion.CarMotionData[23].WorldPositionX, "Unused car slot 23 must not contain a position!");
    }

    #endregion // Methods F1 2026
}