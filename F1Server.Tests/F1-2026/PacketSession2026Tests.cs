using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Class to test session packet files (F1 2026)
/// </summary>
[TestClass]
public class PacketSession2026Tests
{
    #region Constants

    /// <summary>
    /// Absolute offset of the F1 2026 session core block (fields introduced with F1 2026) within the packet content
    /// </summary>
    private const int SessionCore2026Offset = ConstData.F12026HeaderSize + ConstData.F12025SessionSize;

    /// <summary>
    /// Relative offset of ActiveAeroTrackStatus within the F1 2026 session core block
    /// </summary>
    private const int ActiveAeroTrackStatusOffset = 0;

    /// <summary>
    /// Relative offset of StartReactionTime within the F1 2026 session core block
    /// </summary>
    private const int StartReactionTimeOffset = 164;

    /// <summary>
    /// Relative offset of DynamicRacingLineColourBlind within the F1 2026 session core block
    /// </summary>
    private const int DynamicRacingLineColourBlindOffset = 171;

    /// <summary>
    /// Relative offset of RecurringRewindPrompt within the F1 2026 session core block
    /// </summary>
    private const int RecurringRewindPromptOffset = 172;

    #endregion // Constants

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
    public static void PacketSessionInit(TestContext testContext)
    {
        var isFile = File.Exists(@"SampleData/F1-2026-MelbourneQ3-Session.packet");

        if (isFile)
        {
            _packetAnalyzer = new PacketAnalyzer();

            _packetContent = File.ReadAllBytes(@"SampleData/F1-2026-MelbourneQ3-Session.packet");

            _packetData = new ReceivedPacketData();

            _packetData.SetRawData(_packetContent);

            var isCorrect = _packetData.PacketHeader != null;

            Assert.IsTrue(isCorrect, "Initialize of session packets failed!");
        }
        else
        {
            Assert.IsTrue(isFile, "File F1-2026-MelbourneQ3-Session.packet is missing!");
        }
    }

    #endregion // Initializer/Cleanup

    #region Static methods

    /// <summary>
    /// Creates a synthetic F1 2026 session packet with distinguishable, non-default values for the new
    /// F1 2026 fields, so their parser offsets can be verified without relying on the up-converted 2025 sample
    /// </summary>
    /// <returns>Packet header and content of the synthetic packet</returns>
    private static (PacketHeader Header, byte[] Content) CreateSyntheticSession2026Packet()
    {
        var content = new byte[ConstData.F12026HeaderSize + ConstData.F12026SessionSize];

        content[0] = (byte)(2026 & 0xFF);
        content[1] = (byte)((2026 >> 8) & 0xFF);

        content[SessionCore2026Offset + ActiveAeroTrackStatusOffset] = 1;

        BitConverter.GetBytes(0.5234f).CopyTo(content, SessionCore2026Offset + StartReactionTimeOffset);

        content[SessionCore2026Offset + DynamicRacingLineColourBlindOffset] = 2;

        content[SessionCore2026Offset + RecurringRewindPromptOffset] = 1;

        var receivedData = new ReceivedPacketData();

        receivedData.SetRawData(content);

        Assert.IsNotNull(receivedData.PacketHeader, "Synthetic F1 2026 session header could not be created!");

        return (receivedData.PacketHeader, content);
    }

    /// <summary>
    /// Writes the zones of one array, the start of zone n is the base value plus 20 n, its end the base value plus 10.25 plus 20 n
    /// </summary>
    /// <param name="writer">Packet writer</param>
    /// <param name="zoneCount">Number of zones to write</param>
    /// <param name="baseStart">Start of the first zone</param>
    private static void WriteZones(SyntheticPacketWriter writer, int zoneCount, float baseStart)
    {
        for (var zone = 0; zone < zoneCount; zone++)
        {
            writer.WriteFloat(baseStart + (20 * zone));
            writer.WriteFloat(baseStart + 10.25f + (20 * zone));
        }
    }

    /// <summary>
    /// Decodes the recorded session packet whose F1 2026 block is overwritten with distinct values
    /// </summary>
    /// <returns>Decoded F1 2026 session data</returns>
    private static ISessionData2026 DecodeSyntheticFields()
    {
        var writer = new SyntheticPacketWriter(_packetContent, ConstData.F12026HeaderSize);

        writer.MoveTo(ConstData.F12025SessionSize);

        writer.WriteByte(1);
        writer.WriteByte(5);

        WriteZones(writer, 8, 100.25f);

        writer.WriteByte(3);

        WriteZones(writer, 8, 500.25f);

        writer.WriteByte(4);

        WriteZones(writer, 4, 900.25f);

        writer.WriteFloat(0.375f);
        writer.WriteByte(1);
        writer.WriteByte(2);
        writer.WriteByte(0);
        writer.WriteByte(3);
        writer.WriteByte(0);

        var session = _packetAnalyzer.GetSessionData(writer.CreatePacketHeader(), writer.Content);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            return sessionData;
        }

        Assert.Fail("Synthetic F1 2026 session packet did not produce an ISessionData2026 object!");

        return new SessionData2026();
    }

    #endregion // Static methods

    #region Methods F1 2026

    /// <summary>
    /// Check whether the given file has a correct session data content
    /// </summary>
    [TestMethod]
    public void PacketSessionCheck2026IsCorrectPacketType()
    {
        var isCorrect = _packetData.PacketHeader?.PacketType == PacketTypes.Session;

        Assert.IsTrue(isCorrect, "Packet is not a session packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2026 packet
    /// </summary>
    [TestMethod]
    public void PacketSessionCheck2026IsCorrectGameVersion()
    {
        var isCorrect = _packetData.PacketHeader?.GameVersion == 2026;

        Assert.IsTrue(isCorrect, "Packet is not a F1 2026 packet");
    }

    /// <summary>
    /// Check whether the analyzer constructs a F1 2026 session data object
    /// </summary>
    [TestMethod]
    public void PacketSessionCheck2026IsSessionDataObject()
    {
        var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader!, _packetContent);

        var isCorrect = session is SessionData data && data.PacketData is ISessionData2026;

        Assert.IsTrue(isCorrect, "Packet is not a F1 2026 session data object!");
    }

    /// <summary>
    /// Check track id and name (2026) - the Melbourne race capture maps to track id 0
    /// </summary>
    [TestMethod]
    public void PacketSessionTrack2026ExpectedValue()
    {
        var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader!, _packetContent);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual((short)0, sessionData.TrackId, "Incorrect track id!");
            Assert.AreEqual("Melbourne", sessionData.TrackName, "Incorrect track name!");
        }
        else
        {
            Assert.Fail("Invalid session format, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check the new active aero track status (2026)
    /// </summary>
    [TestMethod]
    public void PacketSessionActiveAeroTrackStatus2026ExpectedValue()
    {
        var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader!, _packetContent);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual(0, sessionData.ActiveAeroTrackStatus, "Incorrect active aero track status!");
        }
        else
        {
            Assert.Fail("Invalid session format, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check the new start reaction time (2026)
    /// </summary>
    [TestMethod]
    public void PacketSessionStartReactionTime2026ExpectedValue()
    {
        var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader!, _packetContent);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual(0, sessionData.StartReactionTime, "Incorrect start reaction time!");
        }
        else
        {
            Assert.Fail("Invalid session format, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check the new traction control assist (2026)
    /// </summary>
    [TestMethod]
    public void PacketSessionTractionControlAssist2026ExpectedValue()
    {
        var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader!, _packetContent);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual((ushort)2, sessionData.TractionControlAssist, "Incorrect traction control assist!");
        }
        else
        {
            Assert.Fail("Invalid session format, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check the new dynamic racing line colour blind mode (2026)
    /// </summary>
    [TestMethod]
    public void PacketSessionDynamicRacingLineColourBlind2026ExpectedValue()
    {
        var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader!, _packetContent);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual((ushort)0, sessionData.DynamicRacingLineColourBlind, "Incorrect dynamic racing line colour blind mode!");
        }
        else
        {
            Assert.Fail("Invalid session format, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check the new recurring rewind prompt flag (2026)
    /// </summary>
    [TestMethod]
    public void PacketSessionRecurringRewindPrompt2026ExpectedValue()
    {
        var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader!, _packetContent);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.IsFalse(sessionData.RecurringRewindPrompt, "Incorrect recurring rewind prompt flag!");
        }
        else
        {
            Assert.Fail("Invalid session format, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check formula type (2026)
    /// </summary>
    [TestMethod]
    public void PacketSessionFormulaType2026ExpectedF12026()
    {
        if (_packetData.PacketHeader != null && _packetContent?.Length >= ConstData.F12026SessionSize + ConstData.F12026HeaderSize)
        {
            var session = _packetAnalyzer.GetSessionData(_packetData.PacketHeader, _packetContent);

            if (session is SessionData sessionData && sessionData.PacketData is ISessionData2026)
            {
                var isCorrect = sessionData.PacketData?.FormulaType == Formula.F12026;

                Assert.IsTrue(isCorrect, "Invalid formula type!");
            }
            else
            {
                Assert.Fail("Invalid session packet, expected F1 2026!");
            }
        }
        else
        {
            Assert.IsNull(_packetData.PacketHeader, "Invalid F1 2026 packet header or content!");
        }
    }

    /// <summary>
    /// A non-default active aero track status must round-trip through the parser at its documented offset,
    /// so a wrong offset does not stay hidden behind the placeholder value 0 in the up-converted 2025 sample
    /// </summary>
    [TestMethod]
    public void PacketSessionActiveAeroTrackStatus2026SyntheticValueRoundTrips()
    {
        var (header, content) = CreateSyntheticSession2026Packet();

        var session = _packetAnalyzer.GetSessionData(header, content);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual((ushort)1, sessionData.ActiveAeroTrackStatus, "ActiveAeroTrackStatus must decode the synthetic partial-status value!");
        }
        else
        {
            Assert.Fail("Synthetic F1 2026 session packet did not produce an ISessionData2026 object!");
        }
    }

    /// <summary>
    /// A non-default start reaction time must round-trip through the parser at its documented offset,
    /// so a wrong offset does not stay hidden behind the placeholder value 0 in the up-converted 2025 sample
    /// </summary>
    [TestMethod]
    public void PacketSessionStartReactionTime2026SyntheticValueRoundTrips()
    {
        var (header, content) = CreateSyntheticSession2026Packet();

        var session = _packetAnalyzer.GetSessionData(header, content);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual(0.5234f, sessionData.StartReactionTime, 0.0001f, "StartReactionTime must decode the synthetic reaction time value!");
        }
        else
        {
            Assert.Fail("Synthetic F1 2026 session packet did not produce an ISessionData2026 object!");
        }
    }

    /// <summary>
    /// A non-default dynamic racing line colour blind mode must round-trip through the parser at its documented
    /// offset, so a wrong offset does not stay hidden behind the placeholder value 0 in the up-converted 2025 sample
    /// </summary>
    [TestMethod]
    public void PacketSessionDynamicRacingLineColourBlind2026SyntheticValueRoundTrips()
    {
        var (header, content) = CreateSyntheticSession2026Packet();

        var session = _packetAnalyzer.GetSessionData(header, content);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.AreEqual((ushort)2, sessionData.DynamicRacingLineColourBlind, "DynamicRacingLineColourBlind must decode the synthetic Deuteranopia value!");
        }
        else
        {
            Assert.Fail("Synthetic F1 2026 session packet did not produce an ISessionData2026 object!");
        }
    }

    /// <summary>
    /// A non-default recurring rewind prompt flag must round-trip through the parser at its documented offset,
    /// so a wrong offset does not stay hidden behind the placeholder value false in the up-converted 2025 sample
    /// </summary>
    [TestMethod]
    public void PacketSessionRecurringRewindPrompt2026SyntheticValueRoundTrips()
    {
        var (header, content) = CreateSyntheticSession2026Packet();

        var session = _packetAnalyzer.GetSessionData(header, content);

        if (session is SessionData data && data.PacketData is ISessionData2026 sessionData)
        {
            Assert.IsTrue(sessionData.RecurringRewindPrompt, "RecurringRewindPrompt must decode the synthetic true value!");
        }
        else
        {
            Assert.Fail("Synthetic F1 2026 session packet did not produce an ISessionData2026 object!");
        }
    }

    /// <summary>
    /// Check every field of the F1 2026 session block and the first and last entry of each zone array, written over
    /// the recorded session packet with distinct values
    /// </summary>
    [TestMethod]
    [TestCategory("AC10")]
    public void PacketSessionSyntheticFields2026ExpectedValues()
    {
        var sessionData = DecodeSyntheticFields();

        Assert.AreEqual((ushort)1, sessionData.ActiveAeroTrackStatus, "Incorrect active aero track status!");
        Assert.AreEqual((ushort)5, sessionData.NumberActiveAeroZonesFull, "Incorrect number of full active aero zones!");
        Assert.AreEqual(100.25f, sessionData.ActiveAeroZonesFull[0].ZoneStart, "Incorrect start of the first full active aero zone!");
        Assert.AreEqual(110.5f, sessionData.ActiveAeroZonesFull[0].ZoneEnd, "Incorrect end of the first full active aero zone!");
        Assert.AreEqual(240.25f, sessionData.ActiveAeroZonesFull[7].ZoneStart, "Incorrect start of the last full active aero zone!");
        Assert.AreEqual(250.5f, sessionData.ActiveAeroZonesFull[7].ZoneEnd, "Incorrect end of the last full active aero zone!");
        Assert.AreEqual((ushort)3, sessionData.NumberActiveAeroZonesPartial, "Incorrect number of partial active aero zones!");
        Assert.AreEqual(500.25f, sessionData.ActiveAeroZonesPartial[0].ZoneStart, "Incorrect start of the first partial active aero zone!");
        Assert.AreEqual(510.5f, sessionData.ActiveAeroZonesPartial[0].ZoneEnd, "Incorrect end of the first partial active aero zone!");
        Assert.AreEqual(640.25f, sessionData.ActiveAeroZonesPartial[7].ZoneStart, "Incorrect start of the last partial active aero zone!");
        Assert.AreEqual(650.5f, sessionData.ActiveAeroZonesPartial[7].ZoneEnd, "Incorrect end of the last partial active aero zone!");
        Assert.AreEqual((ushort)4, sessionData.NumberDrsZones, "Incorrect number of DRS zones!");
        Assert.AreEqual(900.25f, sessionData.DrsZones[0].ZoneStart, "Incorrect start of the first DRS zone!");
        Assert.AreEqual(910.5f, sessionData.DrsZones[0].ZoneEnd, "Incorrect end of the first DRS zone!");
        Assert.AreEqual(960.25f, sessionData.DrsZones[3].ZoneStart, "Incorrect start of the last DRS zone!");
        Assert.AreEqual(970.5f, sessionData.DrsZones[3].ZoneEnd, "Incorrect end of the last DRS zone!");
        Assert.AreEqual(0.375f, sessionData.StartReactionTime, "Incorrect start reaction time!");
        Assert.AreEqual((ushort)1, sessionData.AntiLockBrakesAssist, "Incorrect anti lock brakes assist!");
        Assert.AreEqual((ushort)2, sessionData.TractionControlAssist, "Incorrect traction control assist!");
        Assert.IsFalse(sessionData.DynamicRacingLineHiVis, "Dynamic racing line hi-vis must be off!");
        Assert.AreEqual((ushort)3, sessionData.DynamicRacingLineColourBlind, "Incorrect dynamic racing line colour blind mode!");
        Assert.IsFalse(sessionData.RecurringRewindPrompt, "Recurring rewind prompt must be off!");
    }

    #endregion // Methods F1 2026
}