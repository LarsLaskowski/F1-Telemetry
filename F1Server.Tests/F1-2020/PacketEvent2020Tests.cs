using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Class to test event packets from F1 2020
/// </summary>
[TestClass]
public class PacketEvent2020Tests
{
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
    public static void PacketEvent2020Init(TestContext testContext)
    {
        var file1 = File.Exists(@"SampleData/F1-2020-Event-TopSpeed.packet");

        if (file1)
        {
            _packetAnalyzer = new PacketAnalyzer();

            var fileContent = File.ReadAllBytes(@"SampleData/F1-2020-Event-TopSpeed.packet");

            _packetData = new ReceivedPacketData();

            _packetData.SetRawData(fileContent);

            var isCorrect = _packetData.PacketHeader != null;

            Assert.IsTrue(isCorrect, "Initialize of event packets failed!");
        }
        else
        {
            Assert.IsTrue(file1, "File F1-2020-Event-TopSpeed.packet is missing!");
        }
    }

    #endregion // Initializer/Cleanup

    #region Methods

    /// <summary>
    /// Check correct packet type
    /// </summary>
    [TestMethod]
    public void PacketEvent2020IsCorrectPacketType()
    {
        var isCorrect = _packetData.PacketHeader?.PacketType == PacketTypes.Event;

        Assert.IsTrue(isCorrect, "Packet is not a event packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2020 packet
    /// </summary>
    [TestMethod]
    public void PacketEvent2020IsCorrectGameVersion()
    {
        var isCorrect = _packetData.PacketHeader?.GameVersion == 2020;

        Assert.IsTrue(isCorrect, "Packet is not a F1 2020 packet");
    }

    /// <summary>
    /// Check whether the analyzer construct the correct class object
    /// </summary>
    [TestMethod]
    public void PacketEvent2020CheckEventDataIsEventDataObject()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");

        var isCorrect = false;
        var eventData = _packetAnalyzer.GetEventData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2020-Event-TopSpeed.packet"));

        if (eventData is EventData data && data.PacketData is EventData2020)
        {
            isCorrect = true;
        }

        Assert.IsTrue(isCorrect, "Packet is not a event data packet");
    }

    /// <summary>
    /// Check if event packet is a top speed packet
    /// </summary>
    [TestMethod]
    public void PacketEvent2020IsTopSpeedPacketExpectedTrue()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");

        var packetData = _packetAnalyzer.GetEventData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2020-Event-TopSpeed.packet"));

        if (packetData is EventData eventData)
        {
            Assert.IsTrue(string.Equals(eventData.EventCode, "SPTP", StringComparison.Ordinal), "No top speed event packet!");
        }
        else
        {
            Assert.Fail("Invalid packet data, expected F1 2020!");
        }
    }

    /// <summary>
    /// Check top speed from packet
    /// </summary>
    [TestMethod]
    public void PacketEvent2020IsTopSpeedExpectedValue()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");

        var packetData = _packetAnalyzer.GetEventData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2020-Event-TopSpeed.packet"));

        if (packetData is EventData eventData && eventData.PacketData?.EventDetails is IEventDataDetails2020 eventDetails)
        {
            Assert.AreEqual(319.895874F, eventDetails.TopSpeed, 0.0001F, "Incorrect top speed value!");
        }
        else
        {
            Assert.Fail("Invalid packet data, expected F1 2020!");
        }
    }

    /// <summary>
    /// Check top speed from packet
    /// </summary>
    [TestMethod]
    public void PacketEvent2020IsTopSpeedVehicleExpectedNineteen()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");

        var packetData = _packetAnalyzer.GetEventData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2020-Event-TopSpeed.packet"));

        if (packetData is EventData eventData && eventData.PacketData?.EventDetails is IEventDataDetails2020 eventDetails)
        {
            Assert.AreEqual(19, eventDetails.VehicleIndex, "Incorrect vehicle value!");
        }
        else
        {
            Assert.Fail("Invalid packet data, expected F1 2020!");
        }
    }

    /// <summary>
    /// Check event type from top speed packet
    /// </summary>
    [TestMethod]
    public void PacketEvent2020IsTopSpeedEventTypeExpectedSpeedTrap()
    {
        Assert.IsNotNull(_packetData.PacketHeader, "Missing packet header!");

        var packetData = _packetAnalyzer.GetEventData(_packetData.PacketHeader, File.ReadAllBytes(@"SampleData/F1-2020-Event-TopSpeed.packet"));

        if (packetData is EventData eventData && eventData.PacketData?.EventDetails is IEventDataDetails2020 eventDetails)
        {
            Assert.AreEqual(EventType.SpeedTrap, eventDetails.EventType, "Incorrect event type!");
        }
        else
        {
            Assert.Fail("Invalid packet data, expected F1 2020!");
        }
    }

    /// <summary>
    /// Check the event type and all seven penalty fields of a synthetic penalty event; the infringement type 44 of
    /// the game (unserved stop and go) passes through the insertion of the F1 2022 values
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void PacketEvent2020SyntheticPenaltyExpectedValues()
    {
        var writer = new SyntheticPacketWriter(2020, ConstData.F12020HeaderSize, ConstData.F12020EventSize);

        writer.WriteAscii("PENA");
        writer.WriteByte(4);
        writer.WriteByte(44);
        writer.WriteByte(7);
        writer.WriteByte(12);
        writer.WriteByte(9);
        writer.WriteByte(15);
        writer.WriteByte(3);

        var packetData = _packetAnalyzer.GetEventData(writer.CreatePacketHeader(), writer.Content);

        if (packetData is EventData eventData && eventData.PacketData?.EventDetails is IEventDataDetails2020 eventDetails)
        {
            Assert.AreEqual("PENA", eventData.EventCode, "Incorrect event code!");
            Assert.AreEqual(EventType.Penalty, eventDetails.EventType, "Incorrect event type!");
            Assert.AreEqual(PenaltyType.TimePenalty, eventDetails.PenaltyType, "Incorrect penalty type!");
            Assert.AreEqual(InfringementType.UnservedStopAndGo, eventDetails.PenaltyInfringementType, "Incorrect infringement type!");
            Assert.AreEqual((ushort)7, eventDetails.VehicleIndex, "Incorrect vehicle index!");
            Assert.AreEqual((ushort)12, eventDetails.PenaltyOtherVehicleIndex, "Incorrect other vehicle index!");
            Assert.AreEqual((ushort)9, eventDetails.PenaltyTimeGained, "Incorrect penalty time!");
            Assert.AreEqual((ushort)15, eventDetails.PenaltyLapNumber, "Incorrect lap number!");
            Assert.AreEqual((ushort)3, eventDetails.PenaltyPlacesGained, "Incorrect places gained!");
        }
        else
        {
            Assert.Fail("Invalid packet data, expected a F1 2020 penalty event!");
        }
    }

    #endregion // Methods
}