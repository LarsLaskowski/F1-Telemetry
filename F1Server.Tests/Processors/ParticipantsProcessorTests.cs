using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Data;
using F1Server.Service.Processors;
using F1Server.Service.Runtime;
using F1Server.Tests.Data;

namespace F1Server.Tests.Processors;

/// <summary>
/// Class to test the participants processor class
/// </summary>
[TestClass]
public class ParticipantsProcessorTests
{
    #region Fields

    /// <summary>
    /// Packet analyzer instance
    /// </summary>
    private static PacketAnalyzer _packetAnalyzer;

    /// <summary>
    /// Received participants packet data
    /// </summary>
    private static ReceivedPacketData _packetData;

    /// <summary>
    /// Analyzed participants data object
    /// </summary>
    private static Participants? _participantsData;

    #endregion // Fields

    #region Initializer/Cleanup

    /// <summary>
    /// Class initializer
    /// </summary>
    /// <param name="testContext">Context</param>
    [ClassInitialize]
    public static void ParticipantsProcessorInit(TestContext testContext)
    {
        var isFile = File.Exists(@"SampleData/F1-2025-Participants.packet");

        Assert.IsTrue(isFile, "File F1-2025-Participants.packet is missing!");

        _packetAnalyzer = new PacketAnalyzer();

        var fileContent = File.ReadAllBytes(@"SampleData/F1-2025-Participants.packet");

        _packetData = new ReceivedPacketData();

        _packetData.SetRawData(fileContent);

        Assert.IsNotNull(_packetData.PacketHeader, "Test packet file (2025) is not a participants file!");
        Assert.AreEqual(PacketTypes.Participants, _packetData.PacketHeader.PacketType, "Test packet file (2025) is not a participants file!");

        var participantsData = _packetAnalyzer.GetParticipantsData(_packetData.PacketHeader, _packetData.PacketRawData);

        if (participantsData is Participants participantsDataObj)
        {
            _participantsData = participantsDataObj;
        }

        Assert.IsNotNull(_participantsData, "Participants data object (2025) is null!");
    }

    #endregion // Initializer/Cleanup

    #region Test methods

    /// <summary>
    /// Method to test that processed participants cache their live driver data reference
    /// </summary>
    [TestMethod]
    public void ProcessParticipantsPacketExpectedCachedLiveDataReference()
    {
        var packetHeader = _packetData.PacketHeader;
        var sessionRuntimeData = TestData.LiveSessionProcessor.Session;

        Assert.IsNotNull(packetHeader, $"Packet header variable ({TestData.LiveSessionGameVersion}) is null!");
        Assert.IsNotNull(sessionRuntimeData?.CurrentSession, $"Current session data ({TestData.LiveSessionGameVersion}) is null!");

        var participantsProcessor = TestData.LiveSessionProcessor.GetProcessor(packetHeader);

        Assert.IsInstanceOfType<ParticipantsProcessor>(participantsProcessor);

        // First packet creates participants, second packet associates the runtime objects held in the session
        var isProcessed = participantsProcessor.Process(_participantsData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, $"Participants packet ({TestData.LiveSessionGameVersion}) not correctly processed!");

        isProcessed = participantsProcessor.Process(_participantsData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, $"Participants packet ({TestData.LiveSessionGameVersion}) not correctly processed (second pass)!");

        var validParticipants = sessionRuntimeData.Participants.Values.Where(p => p.IsValidObject).ToList();

        Assert.IsNotEmpty(validParticipants, $"No valid participants created ({TestData.LiveSessionGameVersion})!");

        foreach (var participantData in validParticipants)
        {
            var driverListEntry = sessionRuntimeData.CurrentSession.Drivers.Find(d => d.DbId == participantData.ParticipantDbId);

            Assert.IsNotNull(participantData.LiveData, $"Live driver data is not cached for participant {participantData.ParticipantDbId}!");
            Assert.AreSame(driverListEntry, participantData.LiveData, $"Cached live driver data is not the list entry for participant {participantData.ParticipantDbId}!");
        }
    }

    /// <summary>
    /// Method to test that the first participants packet of a session already stores the filled runtime data of every
    /// participant in the session, the live positions need driver and team from the first packet on
    /// </summary>
    [TestMethod]
    public void ProcessParticipantsPacketFirstPacketStoresFilledRuntimeData()
    {
        const long sessionDbId = 480500;

        var packetHeader = _packetData.PacketHeader;
        var sessionRuntimeData = new SessionRuntimeData(TestData.LiveSessionGameVersion, (ulong)sessionDbId, SessionType.Race)
                                 {
                                     IsRecordable = true,
                                     SessionDbId = sessionDbId,
                                     CurrentSession = new LiveSessionData
                                                      {
                                                          DbId = sessionDbId,
                                                          SessionGameId = (ulong)sessionDbId,
                                                          SessionType = SessionType.Race
                                                      }
                                 };

        Assert.IsNotNull(packetHeader, $"Packet header variable ({TestData.LiveSessionGameVersion}) is null!");

        var participantsProcessor = TestData.LiveSessionProcessor.GetProcessor(packetHeader);

        Assert.IsNotNull(participantsProcessor, $"No participants processor ({TestData.LiveSessionGameVersion}) created!");

        var isProcessed = participantsProcessor.Process(_participantsData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, $"Participants packet ({TestData.LiveSessionGameVersion}) not correctly processed!");
        Assert.IsNotEmpty(sessionRuntimeData.Participants, $"No participants created ({TestData.LiveSessionGameVersion})!");

        foreach (var participantData in sessionRuntimeData.Participants.Values)
        {
            Assert.IsFalse(string.IsNullOrEmpty(participantData.DriverName), $"The driver of car {participantData.ArrayIndex} must be known after the first packet!");
            Assert.IsGreaterThan(0L, participantData.ParticipantDbId, $"The participant of car {participantData.ArrayIndex} must be stored after the first packet!");
            Assert.IsNotNull(participantData.LiveData, $"The live data of car {participantData.ArrayIndex} must exist after the first packet!");
        }
    }

    #endregion // Test methods
}