using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Class to test event packet files (F1 2026)
/// </summary>
[TestClass]
public class PacketEvent2026Tests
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
    public static void PacketEventInit(TestContext testContext)
    {
        var isFile = File.Exists(@"SampleData/F1-2026-MelbourneRace-Event-SessionStart.packet");

        if (isFile)
        {
            _packetAnalyzer = new PacketAnalyzer();

            _packetContent = File.ReadAllBytes(@"SampleData/F1-2026-MelbourneRace-Event-SessionStart.packet");

            _packetData = new ReceivedPacketData();

            _packetData.SetRawData(_packetContent);

            var isCorrect = _packetData.PacketHeader != null;

            Assert.IsTrue(isCorrect, "Initialize of event packets failed!");
        }
        else
        {
            Assert.IsTrue(isFile, "File F1-2026-MelbourneRace-Event-SessionStart.packet is missing!");
        }
    }

    #endregion // Initializer/Cleanup

    #region Static methods

    /// <summary>
    /// Decodes a synthetic event packet
    /// </summary>
    /// <param name="eventCode">Event string code</param>
    /// <param name="writePayload">Action that writes the event details</param>
    /// <returns>Event code and decoded event details</returns>
    private static (string EventCode, IEventDataDetails2026 Details) DecodeSyntheticEvent(string eventCode, Action<SyntheticPacketWriter> writePayload)
    {
        var writer = new SyntheticPacketWriter(2026, ConstData.F12026HeaderSize, ConstData.F12026EventSize);

        writer.WriteAscii(eventCode);

        writePayload(writer);

        var eventData = new PacketAnalyzer().GetEventData(writer.CreatePacketHeader(), writer.Content);

        if (eventData is EventData data && data.PacketData is IEventDataBase baseData && baseData.EventDetails is IEventDataDetails2026 details)
        {
            return (baseData.EventCode, details);
        }

        Assert.Fail($"Synthetic F1 2026 event packet {eventCode} did not produce F1 2026 event details!");

        return (string.Empty, new EventDataDetails2026());
    }

    #endregion // Static methods

    #region Methods F1 2026

    /// <summary>
    /// Check whether the given file has a correct event data content
    /// </summary>
    [TestMethod]
    public void PacketEventCheckEvent2026IsCorrectPacketType()
    {
        var isCorrect = _packetData.PacketHeader?.PacketType == PacketTypes.Event;

        Assert.IsTrue(isCorrect, "Packet is not an event packet!");
    }

    /// <summary>
    /// Check whether the given file is a F1 2026 packet
    /// </summary>
    [TestMethod]
    public void PacketEventCheckEvent2026IsCorrectGameVersion()
    {
        var isCorrect = _packetData.PacketHeader?.GameVersion == 2026;

        Assert.IsTrue(isCorrect, "Packet is not a F1 2026 packet");
    }

    /// <summary>
    /// Check that the session start event code is parsed (2026)
    /// </summary>
    [TestMethod]
    public void PacketEventSessionStartCode2026ExpectedValue()
    {
        var eventData = _packetAnalyzer.GetEventData(_packetData.PacketHeader!, _packetContent);

        if (eventData is EventData data && data.PacketData is IEventDataBase baseData)
        {
            Assert.AreEqual("SSTA", baseData.EventCode, "Incorrect event code!");
        }
        else
        {
            Assert.Fail("Invalid event packet, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check that the event data class recognizes the sample as a session start event and not as any
    /// other convenience event flag (2026)
    /// </summary>
    [TestMethod]
    public void PacketEventSessionStart2026IsRecognizedAsSessionStart()
    {
        var eventData = _packetAnalyzer.GetEventData(_packetData.PacketHeader!, _packetContent);

        if (eventData is EventData data)
        {
            Assert.IsTrue(data.IsSessionStart, "Event data must be recognized as a session start event!");
            Assert.IsFalse(data.IsSessionEnd, "Event data must not be recognized as a session end event!");
            Assert.IsFalse(data.IsFlashback, "Event data must not be recognized as a flashback event!");
        }
        else
        {
            Assert.Fail("Invalid event packet, expected F1 2026!");
        }
    }

    /// <summary>
    /// The session start event carries no additional event details in any F1 game version, so the
    /// detail fields must stay at their unset default values instead of leftover data from a previous
    /// packet
    /// </summary>
    [TestMethod]
    public void PacketEventSessionStartDetails2026ExpectedDefaultValues()
    {
        var eventData = _packetAnalyzer.GetEventData(_packetData.PacketHeader!, _packetContent);

        if (eventData is EventData data && data.PacketData is IEventDataBase baseData)
        {
            Assert.AreEqual(EventType.Unknown, baseData.EventDetails.EventType, "Session start must not carry an event type!");
            Assert.AreEqual((ushort)0, baseData.EventDetails.VehicleIndex, "Session start must not carry a vehicle index!");
            Assert.AreEqual(0F, baseData.EventDetails.FastestLap, 0.0001F, "Session start must not carry a fastest lap time!");
        }
        else
        {
            Assert.Fail("Invalid event packet, expected F1 2026!");
        }
    }

    /// <summary>
    /// Check the fastest lap event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticFastestLap2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("FTLP",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(9);
                                                            writer.WriteFloat(83.25f);
                                                        });

        Assert.AreEqual("FTLP", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.FastestLap, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)9, details.VehicleIndex, "Incorrect vehicle index!");
        Assert.AreEqual(83.25f, details.FastestLap, "Incorrect fastest lap time!");
    }

    /// <summary>
    /// Check the retirement event, the reason 8 of the game is the mechanical failure
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticRetirement2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("RTMT",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(13);
                                                            writer.WriteByte(8);
                                                        });

        Assert.AreEqual("RTMT", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.Retirement, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)13, details.VehicleIndex, "Incorrect vehicle index!");
        Assert.AreEqual(ResultReason.MechanicalFailure, details.RetirementReason, "Incorrect retirement reason!");
    }

    /// <summary>
    /// Check the DRS disabled event, the reason 3 of the game is the minimum lap not reached
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticDrsDisabled2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("DRSD",
                                                        writer => writer.WriteByte(3));

        Assert.AreEqual("DRSD", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.DrsDisabled, details.EventType, "Incorrect event type!");
        Assert.AreEqual(DrsDisabledReason.MinLapNotReached, details.DrsDisabledReason, "Incorrect DRS disabled reason!");
    }

    /// <summary>
    /// Check the team mate in pits event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticTeamMateInPits2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("TMPT",
                                                        writer => writer.WriteByte(6));

        Assert.AreEqual("TMPT", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.TeamMateInPit, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)6, details.VehicleIndex, "Incorrect vehicle index!");
    }

    /// <summary>
    /// Check the race winner event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticRaceWinner2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("RCWN",
                                                        writer => writer.WriteByte(4));

        Assert.AreEqual("RCWN", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.RaceWinner, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)4, details.VehicleIndex, "Incorrect vehicle index!");
    }

    /// <summary>
    /// Check the penalty event, the penalty type 6 of the game is disqualified and the infringement type 40 formation lap parking
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticPenalty2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("PENA",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(6);
                                                            writer.WriteByte(40);
                                                            writer.WriteByte(7);
                                                            writer.WriteByte(12);
                                                            writer.WriteByte(9);
                                                            writer.WriteByte(15);
                                                            writer.WriteByte(3);
                                                        });

        Assert.AreEqual("PENA", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.Penalty, details.EventType, "Incorrect event type!");
        Assert.AreEqual(PenaltyType.Disqualified, details.PenaltyType, "Incorrect penalty type!");
        Assert.AreEqual(InfringementType.FormationLapParking, details.PenaltyInfringementType, "Incorrect infringement type!");
        Assert.AreEqual((ushort)7, details.VehicleIndex, "Incorrect vehicle index!");
        Assert.AreEqual((ushort)12, details.PenaltyOtherVehicleIndex, "Incorrect other vehicle index!");
        Assert.AreEqual((ushort)9, details.PenaltyTimeGained, "Incorrect penalty time!");
        Assert.AreEqual((ushort)15, details.PenaltyLapNumber, "Incorrect lap number!");
        Assert.AreEqual((ushort)3, details.PenaltyPlacesGained, "Incorrect places gained!");
    }

    /// <summary>
    /// Check the speed trap event, the overall fastest flag is zero between non zero neighbors and the driver fastest flag is one
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticSpeedTrap2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("SPTP",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(11);
                                                            writer.WriteFloat(325.5f);
                                                            writer.WriteByte(0);
                                                            writer.WriteByte(1);
                                                            writer.WriteByte(3);
                                                            writer.WriteFloat(330.25f);
                                                        });

        Assert.AreEqual("SPTP", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.SpeedTrap, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)11, details.VehicleIndex, "Incorrect vehicle index!");
        Assert.AreEqual(325.5f, details.TopSpeed, "Incorrect top speed!");
        Assert.IsFalse(details.IsOverallFastestInSession, "Speed trap must not be the overall fastest of the session!");
        Assert.IsTrue(details.IsDriverFastestInSession, "Speed trap must be the fastest of the driver in the session!");
        Assert.AreEqual((ushort)3, details.FastestVehicleIndexInSession, "Incorrect fastest vehicle index of the session!");
        Assert.AreEqual(330.25f, details.FastestSpeedInSession, "Incorrect fastest speed of the session!");
    }

    /// <summary>
    /// Check the start lights event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticStartLights2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("STLG",
                                                        writer => writer.WriteByte(4));

        Assert.AreEqual("STLG", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.StartLights, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)4, details.StartLightsNumbers, "Incorrect number of lights!");
    }

    /// <summary>
    /// Check the drive through served event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticDriveThroughServed2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("DTSV",
                                                        writer => writer.WriteByte(14));

        Assert.AreEqual("DTSV", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.DriveThroughPenaltyServed, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)14, details.VehicleIndex, "Incorrect vehicle index!");
    }

    /// <summary>
    /// Check the stop and go served event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticStopAndGoServed2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("SGSV",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(8);
                                                            writer.WriteFloat(5.5f);
                                                        });

        Assert.AreEqual("SGSV", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.StopAndGoPenaltyServed, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)8, details.VehicleIndex, "Incorrect vehicle index!");
        Assert.AreEqual(5.5f, details.StopAndGoPenaltyTime, "Incorrect stop and go time!");
    }

    /// <summary>
    /// Check the flashback event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticFlashback2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("FLBK",
                                                        writer =>
                                                        {
                                                            writer.WriteUInt32(123456u);
                                                            writer.WriteFloat(456.75f);
                                                        });

        Assert.AreEqual("FLBK", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.Flashback, details.EventType, "Incorrect event type!");
        Assert.AreEqual(123456u, details.FlashbackFrame, "Incorrect flashback frame!");
        Assert.AreEqual(456.75f, details.FlashbackSessionTime, "Incorrect flashback session time!");
    }

    /// <summary>
    /// Check the button status event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticButtons2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("BUTN",
                                                        writer => writer.WriteUInt32(0x12345678u));

        Assert.AreEqual("BUTN", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.Buttons, details.EventType, "Incorrect event type!");
        Assert.AreEqual(0x12345678u, details.ButtonsTriggered, "Incorrect buttons!");
    }

    /// <summary>
    /// Check the red flag event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticRedFlag2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("RDFL",
                                                        writer =>
                                                        {
                                                        });

        Assert.AreEqual("RDFL", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.RedFlag, details.EventType, "Incorrect event type!");
        Assert.IsTrue(details.IsRedFlag, "Red flag must be set!");
    }

    /// <summary>
    /// Check the overtake event
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticOvertake2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("OVTK",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(5);
                                                            writer.WriteByte(9);
                                                        });

        Assert.AreEqual("OVTK", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.Overtake, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)5, details.OvertakingVehicleIndex, "Incorrect overtaking vehicle index!");
        Assert.AreEqual((ushort)9, details.BeingOvertakenVehicleIndex, "Incorrect overtaken vehicle index!");
    }

    /// <summary>
    /// Check the safety car event, the safety car type 1 of the game is the full safety car and the event type 2 returned
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticSafetyCar2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("SCAR",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(1);
                                                            writer.WriteByte(2);
                                                        });

        Assert.AreEqual("SCAR", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.SafetyCar, details.EventType, "Incorrect event type!");
        Assert.AreEqual(SafetyCarStatus.SafetyCar, details.SafetyCarType, "Incorrect safety car type!");
        Assert.AreEqual(SafetyCarEventType.Returned, details.SafetyCarEvent, "Incorrect safety car event!");
    }

    /// <summary>
    /// Check the collision event, the severity byte of the spec follows the vehicle indexes and is not decoded
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void PacketEventSyntheticCollision2026ExpectedValues()
    {
        var (eventCode, details) = DecodeSyntheticEvent("COLL",
                                                        writer =>
                                                        {
                                                            writer.WriteByte(4);
                                                            writer.WriteByte(15);
                                                            writer.WriteByte(2);
                                                        });

        Assert.AreEqual("COLL", eventCode, "Incorrect event code!");
        Assert.AreEqual(EventType.Collision, details.EventType, "Incorrect event type!");
        Assert.AreEqual((ushort)4, details.CollisionVehicleIndex1, "Incorrect first vehicle index!");
        Assert.AreEqual((ushort)15, details.CollisionVehicleIndex2, "Incorrect second vehicle index!");
    }

    #endregion // Methods F1 2026
}