using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests;

/// <summary>
/// Tests of the motion packet conversion across all supported game versions, based on synthetic packets
/// that place known values at the offsets defined by the specification of each game version
/// </summary>
[TestClass]
public class PacketMotionTests
{
    #region Constants

    /// <summary>
    /// Length of truncated test packets, longer than every packet header but shorter than every motion packet
    /// </summary>
    private const int TruncatedPacketLength = 32;

    /// <summary>
    /// Size of the motion data of one car up to F1 2025
    /// </summary>
    private const int CarMotionSizeUntil2025 = 60;

    /// <summary>
    /// Size of the motion data of one car since F1 2026, the G-force values are quantised into 16-bit values
    /// </summary>
    private const int CarMotionSize2026 = 54;

    /// <summary>
    /// Offset of the lateral G-force inside the motion data of one car
    /// </summary>
    private const int GForceLateralOffset = 36;

    /// <summary>
    /// Allowed deviation when comparing float values
    /// </summary>
    private const float Tolerance = 0.0001f;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a synthetic packet header, the packet type of an empty header is the motion packet
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <returns>Parsed packet header</returns>
    private static PacketHeader CreatePacketHeader(int gameVersion, int headerSize)
    {
        var receivedData = CreateReceivedPacketData(gameVersion, new byte[headerSize]);

        Assert.IsNotNull(receivedData.PacketHeader, $"Synthetic header for game version {gameVersion} could not be created!");

        return receivedData.PacketHeader;
    }

    /// <summary>
    /// Writes the game version into the given packet content and parses it as received packet
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="packetContent">Raw packet content including the header</param>
    /// <returns>Received packet data</returns>
    private static ReceivedPacketData CreateReceivedPacketData(int gameVersion, byte[] packetContent)
    {
        BitConverter.TryWriteBytes(packetContent.AsSpan(0, sizeof(ushort)), (ushort)gameVersion);

        var receivedData = new ReceivedPacketData();

        receivedData.SetRawData(packetContent);

        return receivedData;
    }

    /// <summary>
    /// Converts the given packet content into motion data and checks the result type
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="packetContent">Raw packet content including the header</param>
    /// <returns>Motion data of the packet</returns>
    private static IMotionBase GetMotion(int gameVersion, int headerSize, byte[] packetContent)
    {
        var packetAnalyzer = new PacketAnalyzer();

        var motionData = packetAnalyzer.GetMotionData(CreatePacketHeader(gameVersion, headerSize), packetContent);

        Assert.IsInstanceOfType<MotionData>(motionData, $"F1 {gameVersion} motion packet was not transformed into motion data!");

        var packetData = ((MotionData)motionData).PacketData;

        Assert.IsNotNull(packetData, $"F1 {gameVersion} motion packet contains no data!");

        return packetData;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that a truncated motion packet is rejected instead of reading past the packet end
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize)]
    [DataRow(2022, ConstData.F12022HeaderSize)]
    [DataRow(2023, ConstData.F12023HeaderSize)]
    [DataRow(2024, ConstData.F12024HeaderSize)]
    [DataRow(2025, ConstData.F12025HeaderSize)]
    [DataRow(2026, ConstData.F12026HeaderSize)]
    public void GetMotionDataTruncatedPacketReturnsNull(int gameVersion, int headerSize)
    {
        var packetAnalyzer = new PacketAnalyzer();

        var motionData = packetAnalyzer.GetMotionData(CreatePacketHeader(gameVersion, headerSize), new byte[TruncatedPacketLength]);

        Assert.IsNull(motionData, $"Truncated F1 {gameVersion} motion packet must not produce an object!");
        Assert.IsFalse(string.IsNullOrEmpty(packetAnalyzer.LastError), $"Truncated F1 {gameVersion} motion packet must report an error!");
    }

    /// <summary>
    /// Test to verify that a motion packet that is one byte too short is rejected, which guards the expected packet size
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize, ConstData.F12021MotionSize)]
    [DataRow(2022, ConstData.F12022HeaderSize, ConstData.F12022MotionSize)]
    [DataRow(2023, ConstData.F12023HeaderSize, ConstData.F12023MotionSize)]
    [DataRow(2024, ConstData.F12024HeaderSize, ConstData.F12024MotionSize)]
    [DataRow(2025, ConstData.F12025HeaderSize, ConstData.F12025MotionSize)]
    [DataRow(2026, ConstData.F12026HeaderSize, ConstData.F12026MotionSize)]
    public void GetMotionDataOneByteTooShortReturnsNull(int gameVersion, int headerSize, int motionSize)
    {
        var packetAnalyzer = new PacketAnalyzer();

        var motionData = packetAnalyzer.GetMotionData(CreatePacketHeader(gameVersion, headerSize), new byte[headerSize + motionSize - 1]);

        Assert.IsNull(motionData, $"F1 {gameVersion} motion packet with one missing byte must not produce an object!");
    }

    /// <summary>
    /// Test to verify that the packet sizes match the documented total motion packet sizes of each game version
    /// </summary>
    /// <param name="gameVersion">Game version of the documented packet size</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    /// <param name="documentedPacketSize">Total motion packet size from the specification of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize, ConstData.F12021MotionSize, 1464)]
    [DataRow(2022, ConstData.F12022HeaderSize, ConstData.F12022MotionSize, 1464)]
    [DataRow(2023, ConstData.F12023HeaderSize, ConstData.F12023MotionSize, 1349)]
    [DataRow(2024, ConstData.F12024HeaderSize, ConstData.F12024MotionSize, 1349)]
    [DataRow(2025, ConstData.F12025HeaderSize, ConstData.F12025MotionSize, 1349)]
    [DataRow(2026, ConstData.F12026HeaderSize, ConstData.F12026MotionSize, 1325)]
    public void MotionSizeMatchesDocumentedPacketSize(int gameVersion, int headerSize, int motionSize, int documentedPacketSize)
    {
        Assert.AreEqual(documentedPacketSize, headerSize + motionSize, $"F1 {gameVersion} header and motion payload must add up to the documented packet size!");
    }

    /// <summary>
    /// Test to verify that every game version creates its own motion object with the car count of the game version
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    /// <param name="expectedType">Expected motion data type of the game version</param>
    /// <param name="expectedCarCount">Expected number of cars of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize, ConstData.F12021MotionSize, typeof(Motion2021), 22)]
    [DataRow(2022, ConstData.F12022HeaderSize, ConstData.F12022MotionSize, typeof(Motion2022), 22)]
    [DataRow(2023, ConstData.F12023HeaderSize, ConstData.F12023MotionSize, typeof(Motion2023), 22)]
    [DataRow(2024, ConstData.F12024HeaderSize, ConstData.F12024MotionSize, typeof(Motion2024), 22)]
    [DataRow(2025, ConstData.F12025HeaderSize, ConstData.F12025MotionSize, typeof(Motion2025), ConstData.F12025MaxCars)]
    [DataRow(2026, ConstData.F12026HeaderSize, ConstData.F12026MotionSize, typeof(Motion2026), ConstData.F12026MaxCars)]
    public void GetMotionDataFullPacketReturnsVersionSpecificObject(int gameVersion, int headerSize, int motionSize, Type expectedType, int expectedCarCount)
    {
        var motion = GetMotion(gameVersion, headerSize, new byte[headerSize + motionSize]);

        Assert.IsInstanceOfType(motion, expectedType, $"F1 {gameVersion} motion packet must create the matching motion object!");
        Assert.HasCount(expectedCarCount, motion.CarMotionData, $"F1 {gameVersion} motion data must hold every car of the game version!");
    }

    /// <summary>
    /// Test to verify that the world position of the last car is read at the offset given by the car size of the
    /// game version, so a wrong per-car stride shows up for every game version
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    /// <param name="carMotionSize">Size of the motion data of one car</param>
    /// <param name="lastCarIndex">Index of the last car of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize, ConstData.F12021MotionSize, CarMotionSizeUntil2025, 21)]
    [DataRow(2022, ConstData.F12022HeaderSize, ConstData.F12022MotionSize, CarMotionSizeUntil2025, 21)]
    [DataRow(2023, ConstData.F12023HeaderSize, ConstData.F12023MotionSize, CarMotionSizeUntil2025, 21)]
    [DataRow(2024, ConstData.F12024HeaderSize, ConstData.F12024MotionSize, CarMotionSizeUntil2025, 21)]
    [DataRow(2025, ConstData.F12025HeaderSize, ConstData.F12025MotionSize, CarMotionSizeUntil2025, 21)]
    [DataRow(2026, ConstData.F12026HeaderSize, ConstData.F12026MotionSize, CarMotionSize2026, 23)]
    public void GetMotionDataLastCarWorldPositionIsReadAtCarOffset(int gameVersion, int headerSize, int motionSize, int carMotionSize, int lastCarIndex)
    {
        var packetContent = new byte[headerSize + motionSize];

        var carOffset = headerSize + (lastCarIndex * carMotionSize);

        BitConverter.TryWriteBytes(packetContent.AsSpan(carOffset), 123.5f);
        BitConverter.TryWriteBytes(packetContent.AsSpan(carOffset + (2 * sizeof(float))), -456.25f);

        var motion = GetMotion(gameVersion, headerSize, packetContent);

        Assert.AreEqual(123.5f, motion.CarMotionData[lastCarIndex].WorldPositionX, Tolerance, $"Wrong world position X of the last F1 {gameVersion} car!");
        Assert.AreEqual(-456.25f, motion.CarMotionData[lastCarIndex].WorldPositionZ, Tolerance, $"Wrong world position Z of the last F1 {gameVersion} car!");
    }

    /// <summary>
    /// Test to verify that the G-force values are read as floats up to F1 2025 and as quantised 16-bit values since F1 2026
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize, ConstData.F12021MotionSize)]
    [DataRow(2022, ConstData.F12022HeaderSize, ConstData.F12022MotionSize)]
    [DataRow(2023, ConstData.F12023HeaderSize, ConstData.F12023MotionSize)]
    [DataRow(2024, ConstData.F12024HeaderSize, ConstData.F12024MotionSize)]
    [DataRow(2025, ConstData.F12025HeaderSize, ConstData.F12025MotionSize)]
    public void GetMotionDataGForceUntil2025IsReadAsFloat(int gameVersion, int headerSize, int motionSize)
    {
        var packetContent = new byte[headerSize + motionSize];

        BitConverter.TryWriteBytes(packetContent.AsSpan(headerSize + GForceLateralOffset), 2.75f);

        var motion = GetMotion(gameVersion, headerSize, packetContent);

        Assert.AreEqual(2.75f, motion.CarMotionData[0].GForceLateral, Tolerance, $"F1 {gameVersion} lateral G-force must be read as float!");
    }

    /// <summary>
    /// Test to verify that the quantised F1 2026 G-force values are divided by 1000 and the following yaw is read
    /// directly behind them
    /// </summary>
    [TestMethod]
    public void GetMotionDataGForce2026IsDequantised()
    {
        var packetContent = new byte[ConstData.F12026HeaderSize + ConstData.F12026MotionSize];

        var carOffset = ConstData.F12026HeaderSize;

        BitConverter.TryWriteBytes(packetContent.AsSpan(carOffset + GForceLateralOffset), (short)-2750);
        BitConverter.TryWriteBytes(packetContent.AsSpan(carOffset + GForceLateralOffset + (3 * sizeof(short))), 1.5f);

        var motion = GetMotion(2026, ConstData.F12026HeaderSize, packetContent);

        Assert.AreEqual(-2.75f, motion.CarMotionData[0].GForceLateral, Tolerance, "F1 2026 lateral G-force must be dequantised!");
        Assert.AreEqual(1.5f, motion.CarMotionData[0].Yaw, Tolerance, "F1 2026 yaw must follow the quantised G-force values!");
    }

    /// <summary>
    /// Test to verify that the 16-bit direction vectors are converted into normalised floats
    /// </summary>
    [TestMethod]
    public void GetMotionDataDirectionVectorsAreNormalised()
    {
        var packetContent = new byte[ConstData.F12025HeaderSize + ConstData.F12025MotionSize];

        // Forward direction X follows the six float values of position and velocity
        BitConverter.TryWriteBytes(packetContent.AsSpan(ConstData.F12025HeaderSize + (6 * sizeof(float))), (short)-32767);

        var motion = GetMotion(2025, ConstData.F12025HeaderSize, packetContent);

        Assert.AreEqual(-1.0f, motion.CarMotionData[0].WorldForwardDirX, Tolerance, "Direction vector must be normalised to -1.0 - 1.0!");
    }

    /// <summary>
    /// Test to verify that the additional player car data of F1 2021 and F1 2022 is read behind the motion data of all cars
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize, ConstData.F12021MotionSize)]
    [DataRow(2022, ConstData.F12022HeaderSize, ConstData.F12022MotionSize)]
    public void GetMotionDataPlayerCarDataIsReadBehindAllCars(int gameVersion, int headerSize, int motionSize)
    {
        var packetContent = new byte[headerSize + motionSize];

        var playerDataOffset = headerSize + (22 * CarMotionSizeUntil2025);

        BitConverter.TryWriteBytes(packetContent.AsSpan(playerDataOffset), 0.125f);
        BitConverter.TryWriteBytes(packetContent.AsSpan(playerDataOffset + (15 * sizeof(float))), 33.5f);
        BitConverter.TryWriteBytes(packetContent.AsSpan(headerSize + motionSize - sizeof(float)), 0.25f);

        var motion = GetMotion(gameVersion, headerSize, packetContent);

        Assert.IsInstanceOfType<IMotion2021>(motion, $"F1 {gameVersion} motion data must contain the additional player car data!");

        var playerCarData = (IMotion2021)motion;

        Assert.AreEqual(0.125f, playerCarData.SuspensionPosition.RearLeft, Tolerance, $"Wrong rear left suspension position of F1 {gameVersion}!");
        Assert.AreEqual(33.5f, playerCarData.WheelSpeed.FrontRight, Tolerance, $"Wrong front right wheel speed of F1 {gameVersion}!");
        Assert.AreEqual(0.25f, playerCarData.FrontWheelsAngle, Tolerance, $"Wrong front wheels angle of F1 {gameVersion}!");
    }

    /// <summary>
    /// Test to verify that motion data since F1 2023 does not contain the additional player car data any more
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    [TestMethod]
    [DataRow(2023, ConstData.F12023HeaderSize, ConstData.F12023MotionSize)]
    [DataRow(2024, ConstData.F12024HeaderSize, ConstData.F12024MotionSize)]
    [DataRow(2025, ConstData.F12025HeaderSize, ConstData.F12025MotionSize)]
    [DataRow(2026, ConstData.F12026HeaderSize, ConstData.F12026MotionSize)]
    public void GetMotionDataSince2023HasNoPlayerCarData(int gameVersion, int headerSize, int motionSize)
    {
        var motion = GetMotion(gameVersion, headerSize, new byte[headerSize + motionSize]);

        Assert.IsNotInstanceOfType<IMotion2021>(motion, $"F1 {gameVersion} motion data must not contain the additional player car data!");
    }

    /// <summary>
    /// Test to verify that motion packets of game versions without motion support are not converted
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    [TestMethod]
    [DataRow(2019, ConstData.F12019HeaderSize)]
    [DataRow(2020, ConstData.F12020HeaderSize)]
    public void GetMotionDataUnsupportedGameVersionReturnsNull(int gameVersion, int headerSize)
    {
        var packetAnalyzer = new PacketAnalyzer();

        var motionData = packetAnalyzer.GetMotionData(CreatePacketHeader(gameVersion, headerSize), new byte[2048]);

        Assert.IsNull(motionData, $"F1 {gameVersion} motion packets are not supported and must not produce an object!");
    }

    /// <summary>
    /// Test to verify that the complete packet analysis keeps mapping motion packets of game versions without motion
    /// support to unknown data, so they are not reported as analyzer errors
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    [TestMethod]
    [DataRow(2019)]
    [DataRow(2020)]
    public void GetPacketDataUnsupportedMotionReturnsUnknownData(int gameVersion)
    {
        var receivedData = CreateReceivedPacketData(gameVersion, new byte[2048]);

        var packetAnalyzer = new PacketAnalyzer();

        var packetData = packetAnalyzer.GetPacketData(receivedData);

        Assert.IsInstanceOfType<UnknownData>(packetData, $"F1 {gameVersion} motion packets must stay unknown data!");
    }

    /// <summary>
    /// Test to verify that the complete packet analysis decodes motion packets of supported game versions
    /// </summary>
    /// <param name="gameVersion">Game version to encode in the header</param>
    /// <param name="headerSize">Header size of the game version</param>
    /// <param name="motionSize">Expected motion payload size of the game version</param>
    [TestMethod]
    [DataRow(2021, ConstData.F12021HeaderSize, ConstData.F12021MotionSize)]
    [DataRow(2023, ConstData.F12023HeaderSize, ConstData.F12023MotionSize)]
    [DataRow(2026, ConstData.F12026HeaderSize, ConstData.F12026MotionSize)]
    public void GetPacketDataSupportedMotionReturnsMotionData(int gameVersion, int headerSize, int motionSize)
    {
        var receivedData = CreateReceivedPacketData(gameVersion, new byte[headerSize + motionSize]);

        var packetAnalyzer = new PacketAnalyzer();

        var packetData = packetAnalyzer.GetPacketData(receivedData);

        Assert.IsInstanceOfType<MotionData>(packetData, $"F1 {gameVersion} motion packets must be decoded into motion data!");
    }

    #endregion // Methods
}