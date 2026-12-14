using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Data;
using F1Server.Service.Processors;
using F1Server.Service.Runtime;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.Processors;

/// <summary>
/// Tests of the error handling of the packet processors: a failing processor records the exception type and
/// reports a failure, an unexpected data object is ignored, each with and without a logger
/// </summary>
[TestClass]
public class ProcessorErrorHandlingTests
{
    #region Constants

    /// <summary>
    /// Database id of the test session
    /// </summary>
    private const long SessionDbId = 470700;

    /// <summary>
    /// Exception type recorded for a missing object
    /// </summary>
    private const string NullReferenceExceptionName = "NullReferenceException";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a service provider with or without logger and the given telemetry writer
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    /// <param name="telemetryWriter">Telemetry writer, or null for none</param>
    /// <param name="recordingLogger">Logger recording the events when a logger is available, or null for a logger that discards them</param>
    /// <returns>Service provider</returns>
    private static ServiceProvider CreateServiceProvider(bool hasLogger, RecordingTelemetryWriter? telemetryWriter = null, RecordingLogger? recordingLogger = null)
    {
        var services = new ServiceCollection();

        services.AddSingleton(new F1ServerApplicationData
                              {
                                  Logger = hasLogger ? (recordingLogger ?? (ILogger)NullLogger.Instance) : null!,
                                  TelemetryWriter = telemetryWriter
                              });

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Creates a packet header of the test session
    /// </summary>
    /// <param name="packetType">Packet type</param>
    /// <returns>Packet header</returns>
    private static PacketHeader CreatePacketHeader(PacketTypes packetType)
    {
        return new PacketHeader
               {
                   GameVersion = 2025,
                   PacketType = packetType,
                   UniqueSessionId = (ulong)SessionDbId
               };
    }

    /// <summary>
    /// Creates the runtime game information
    /// </summary>
    /// <returns>Runtime game information</returns>
    private static LiveGameData CreateGameInfo()
    {
        return new LiveGameData
               {
                   GameVersion = 2025
               };
    }

    /// <summary>
    /// Creates a valid, recordable session runtime data object with participants
    /// </summary>
    /// <returns>Session runtime data</returns>
    private static SessionRuntimeData CreateSessionRuntimeData()
    {
        return new SessionRuntimeData(2025, (ulong)SessionDbId, SessionType.Race)
               {
                   HasParticipants = true,
                   IsRecordable = true,
                   IsTelemetryRecording = true,
                   SessionDbId = SessionDbId,
                   CurrentSession = new LiveSessionData
                                    {
                                        DbId = SessionDbId,
                                        SessionGameId = (ulong)SessionDbId,
                                        SessionType = SessionType.Race
                                    }
               };
    }

    /// <summary>
    /// Registers a participant with a started lap at car index 0
    /// </summary>
    /// <param name="sessionRuntimeData">Session runtime data</param>
    /// <param name="isHumanDriver">Is the participant a human driver?</param>
    /// <returns>Participant runtime data</returns>
    private static ParticipantRuntimeData AddParticipant(SessionRuntimeData sessionRuntimeData, bool isHumanDriver)
    {
        var participantRuntimeData = new ParticipantRuntimeData(sessionRuntimeData)
                                     {
                                         CurrentLapNumber = 2,
                                         IsHumanDriver = isHumanDriver,
                                         IsOnRecordableLap = true
                                     };

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(0, participantRuntimeData), "Participant runtime data could not be registered!");

        return participantRuntimeData;
    }

    /// <summary>
    /// Creates a car status packet with an empty car status of every car
    /// </summary>
    /// <returns>Car status packet</returns>
    private static CarStatus CreateCarStatus()
    {
        return new CarStatus(CreatePacketHeader(PacketTypes.CarStatus), new CarStatus2025());
    }

    /// <summary>
    /// Creates a car telemetry packet with an empty car telemetry of every car
    /// </summary>
    /// <returns>Car telemetry packet</returns>
    private static CarTelemetry CreateCarTelemetry()
    {
        return new CarTelemetry(CreatePacketHeader(PacketTypes.CarTelemetry), new CarTelemetry2025());
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// A failing publication of the car status records the exception and reports a failure
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CarStatusProcessorFailingWriterRecordsExceptionType(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        AddParticipant(sessionRuntimeData, true);

        using (var serviceProvider = CreateServiceProvider(hasLogger,
                                                           new RecordingTelemetryWriter
                                                           {
                                                               ThrowOnWriteCarStatus = true
                                                           }))
        {
            var carStatusProcessor = new CarStatusProcessor(serviceProvider, CreatePacketHeader(PacketTypes.CarStatus), CreateGameInfo());

            var isProcessed = carStatusProcessor.Process(CreateCarStatus(), sessionRuntimeData);

            Assert.IsFalse(isProcessed, "A failing car status publication must be reported as failure!");
            Assert.AreEqual("InvalidOperationException", carStatusProcessor.LastExceptionType, "The exception type of the failure must be recorded!");
            Assert.IsNotEmpty(carStatusProcessor.LastException, "The exception text of the failure must be recorded!");
        }
    }

    /// <summary>
    /// A car status packet that cannot be used by the session is ignored without an error
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CarStatusProcessorUnexpectedDataObjectIsIgnored(bool hasLogger)
    {
        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var carStatusProcessor = new CarStatusProcessor(serviceProvider, CreatePacketHeader(PacketTypes.CarStatus), CreateGameInfo());

            var isProcessed = carStatusProcessor.Process(new object(), CreateSessionRuntimeData());

            Assert.IsTrue(isProcessed, "An unexpected data object must be ignored without an error!");
            Assert.AreEqual(string.Empty, carStatusProcessor.LastExceptionType, "Ignoring an unexpected data object must not record an exception type!");
        }
    }

    /// <summary>
    /// A missing car status entry and a participant without lap leave the live data on an unknown tyre
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CarStatusProcessorMissingCarStatusEntryKeepsUnknownTyre(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();
        var participantRuntimeData = AddParticipant(sessionRuntimeData, false);

        participantRuntimeData.LiveData = new LiveDriverData();

        var carStatus = new CarStatus2025();

        carStatus.CarStatusData[0] = null!;

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var carStatusProcessor = new CarStatusProcessor(serviceProvider, CreatePacketHeader(PacketTypes.CarStatus), CreateGameInfo());

            var isProcessed = carStatusProcessor.Process(new CarStatus(CreatePacketHeader(PacketTypes.CarStatus), carStatus), sessionRuntimeData);

            Assert.IsTrue(isProcessed, "A missing car status entry must not fail the processing!");
            Assert.AreEqual(VisualTyreCompound.Unknown, participantRuntimeData.LiveData.CurrentUsedTyre, "The tyre must stay unknown without car status entry!");
        }
    }

    /// <summary>
    /// A missing participant entry records the exception type of the car telemetry processing
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CarTelemetryProcessorMissingParticipantRecordsExceptionType(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(0, null!), "The participant entry could not be registered!");

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var carTelemetryProcessor = new CarTelemetryProcessor(serviceProvider, CreatePacketHeader(PacketTypes.CarTelemetry), CreateGameInfo());

            var isProcessed = carTelemetryProcessor.Process(CreateCarTelemetry(), sessionRuntimeData);

            Assert.IsFalse(isProcessed, "A failing car telemetry processing must be reported as failure!");
            Assert.AreEqual(NullReferenceExceptionName, carTelemetryProcessor.LastExceptionType, "The exception type of the failure must be recorded!");
        }
    }

    /// <summary>
    /// A missing telemetry entry of a recorded lap does not fail the processing
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CarTelemetryProcessorMissingTelemetryEntryIsProcessed(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        AddParticipant(sessionRuntimeData, false);

        var carTelemetry = new CarTelemetry2025();

        carTelemetry.CarTelemetryData[0] = null!;

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var carTelemetryProcessor = new CarTelemetryProcessor(serviceProvider, CreatePacketHeader(PacketTypes.CarTelemetry), CreateGameInfo());

            var isProcessed = carTelemetryProcessor.Process(new CarTelemetry(CreatePacketHeader(PacketTypes.CarTelemetry), carTelemetry), sessionRuntimeData);

            Assert.IsTrue(isProcessed, "A telemetry analysis error must not fail the packet processing!");
            Assert.AreEqual(string.Empty, carTelemetryProcessor.LastExceptionType, "An analysis error must not be recorded as processor failure!");
        }
    }

    /// <summary>
    /// A missing telemetry entry of a recorded lap is logged
    /// </summary>
    [TestMethod]
    public void CarTelemetryProcessorMissingTelemetryEntryIsLogged()
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        AddParticipant(sessionRuntimeData, false);

        var carTelemetry = new CarTelemetry2025();

        carTelemetry.CarTelemetryData[0] = null!;

        var recordingLogger = new RecordingLogger();

        using (var serviceProvider = CreateServiceProvider(true, recordingLogger: recordingLogger))
        {
            var carTelemetryProcessor = new CarTelemetryProcessor(serviceProvider, CreatePacketHeader(PacketTypes.CarTelemetry), CreateGameInfo());

            carTelemetryProcessor.Process(new CarTelemetry(CreatePacketHeader(PacketTypes.CarTelemetry), carTelemetry), sessionRuntimeData);

            Assert.Contains("ErrorAnalyzingCarTelemetryData", recordingLogger.EventNames, "The analysis error must be logged!");
        }
    }

    /// <summary>
    /// A car telemetry data object that cannot be used by the session is ignored without an error
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CarTelemetryProcessorUnexpectedDataObjectIsIgnored(bool hasLogger)
    {
        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var carTelemetryProcessor = new CarTelemetryProcessor(serviceProvider, CreatePacketHeader(PacketTypes.CarTelemetry), CreateGameInfo());

            var isProcessed = carTelemetryProcessor.Process(new object(), CreateSessionRuntimeData());

            Assert.IsTrue(isProcessed, "An unexpected data object must be ignored without an error!");
        }
    }

    /// <summary>
    /// A final classification whose number of cars cannot be read records the exception type and reports a failure
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FinalClassificationProcessorFailingNumberOfCarsRecordsExceptionType(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        sessionRuntimeData.CurrentSession.IsFinished = true;

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new FinalClassificationProcessor(serviceProvider, CreatePacketHeader(PacketTypes.FinalClassification), CreateGameInfo());

            var isProcessed = processor.Process(new FinalClassificationData(CreatePacketHeader(PacketTypes.FinalClassification), new FailingFinalClassification()), sessionRuntimeData);

            Assert.IsFalse(isProcessed, "A failing final classification processing must be reported as failure!");
            Assert.AreEqual("InvalidOperationException", processor.LastExceptionType, "The exception type of the failure must be recorded!");
        }
    }

    /// <summary>
    /// A car entry that cannot be read does not fail the processing
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FinalClassificationProcessorMissingCarEntryIsProcessed(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        sessionRuntimeData.CurrentSession.IsFinished = true;

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new FinalClassificationProcessor(serviceProvider, CreatePacketHeader(PacketTypes.FinalClassification), CreateGameInfo());

            var isProcessed = processor.Process(new FinalClassificationData(CreatePacketHeader(PacketTypes.FinalClassification), new FailingFinalClassification(false)), sessionRuntimeData);

            Assert.IsTrue(isProcessed, "A car entry that cannot be read must not fail the packet processing!");
            Assert.AreEqual(string.Empty, processor.LastExceptionType, "A car entry error must not be recorded as processor failure!");
        }
    }

    /// <summary>
    /// A car entry that cannot be read is logged
    /// </summary>
    [TestMethod]
    public void FinalClassificationProcessorMissingCarEntryIsLogged()
    {
        var recordingLogger = new RecordingLogger();
        var sessionRuntimeData = CreateSessionRuntimeData();

        sessionRuntimeData.CurrentSession.IsFinished = true;

        using (var serviceProvider = CreateServiceProvider(true, recordingLogger: recordingLogger))
        {
            var processor = new FinalClassificationProcessor(serviceProvider, CreatePacketHeader(PacketTypes.FinalClassification), CreateGameInfo());

            processor.Process(new FinalClassificationData(CreatePacketHeader(PacketTypes.FinalClassification), new FailingFinalClassification(false)), sessionRuntimeData);

            Assert.Contains("ErrorProcessingFinalClassificationData", recordingLogger.EventNames, "The car entry error must be logged!");
        }
    }

    /// <summary>
    /// A final classification data object that cannot be used is ignored without an error
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FinalClassificationProcessorUnexpectedDataObjectIsIgnored(bool hasLogger)
    {
        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new FinalClassificationProcessor(serviceProvider, CreatePacketHeader(PacketTypes.FinalClassification), CreateGameInfo());

            var isProcessed = processor.Process(new object(), CreateSessionRuntimeData());

            Assert.IsTrue(isProcessed, "An unexpected data object must be ignored without an error!");
        }
    }

    /// <summary>
    /// A lap positions data object that cannot be used is ignored without an error
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LapPositionsProcessorUnexpectedDataObjectIsIgnored(bool hasLogger)
    {
        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new LapPositionsProcessor(serviceProvider, CreatePacketHeader(PacketTypes.LapPositions), CreateGameInfo());

            var isProcessed = processor.Process(new object(), CreateSessionRuntimeData());

            Assert.IsTrue(isProcessed, "An unexpected data object must be ignored without an error!");
            Assert.AreEqual(string.Empty, processor.LastExceptionType, "Ignoring an unexpected data object must not record an exception type!");
        }
    }

    /// <summary>
    /// A motion packet that cannot be read records the exception type
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MotionProcessorUnreadableMotionRecordsExceptionType(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        sessionRuntimeData.TrackShapeRecorder = new TrackShapeRecorder(470701, 800);

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new MotionProcessor(serviceProvider, CreatePacketHeader(PacketTypes.Motion), CreateGameInfo());

            var isProcessed = processor.Process(new MotionData(CreatePacketHeader(PacketTypes.Motion), new FailingMotion()), sessionRuntimeData);

            Assert.IsFalse(isProcessed, "A failing motion processing must be reported as failure!");
            Assert.AreEqual("InvalidOperationException", processor.LastExceptionType, "The exception type of the failure must be recorded!");
        }
    }

    /// <summary>
    /// A participants packet that cannot be read records the exception type
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ParticipantsProcessorUnreadableParticipantsRecordsExceptionType(bool hasLogger)
    {
        var sessionRuntimeData = CreateSessionRuntimeData();

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new ParticipantsProcessor(serviceProvider, CreatePacketHeader(PacketTypes.Participants), CreateGameInfo());

            var isProcessed = processor.Process(new Participants(CreatePacketHeader(PacketTypes.Participants), new FailingParticipants()), sessionRuntimeData);

            Assert.IsFalse(isProcessed, "A failing participants processing must be reported as failure!");
            Assert.AreEqual("InvalidOperationException", processor.LastExceptionType, "The exception type of the failure must be recorded!");
        }
    }

    /// <summary>
    /// A participants data object that cannot be used is ignored without an error
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ParticipantsProcessorUnexpectedDataObjectIsIgnored(bool hasLogger)
    {
        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new ParticipantsProcessor(serviceProvider, CreatePacketHeader(PacketTypes.Participants), CreateGameInfo());

            var isProcessed = processor.Process(new object(), CreateSessionRuntimeData());

            Assert.IsTrue(isProcessed, "An unexpected data object must be ignored without an error!");
        }
    }

    /// <summary>
    /// A session packet processed without packet header records the exception type
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SessionProcessorMissingPacketHeaderRecordsExceptionType(bool hasLogger)
    {
        var packetContent = File.ReadAllBytes(@"SampleData/F1-2025-Session.packet");
        var packetData = new ReceivedPacketData();

        packetData.SetRawData(packetContent);

        Assert.IsNotNull(packetData.PacketHeader, "The session packet header could not be parsed!");

        var sessionData = new PacketAnalyzer().GetSessionData(packetData.PacketHeader, packetData.PacketRawData);

        Assert.IsNotNull(sessionData, "The session packet could not be analyzed!");

        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new SessionProcessor(serviceProvider, null!, CreateGameInfo());

            var isProcessed = processor.Process(sessionData, CreateSessionRuntimeData());

            Assert.IsFalse(isProcessed, "A failing session processing must be reported as failure!");
            Assert.AreEqual(NullReferenceExceptionName, processor.LastExceptionType, "The exception type of the failure must be recorded!");
        }
    }

    /// <summary>
    /// A session data object that cannot be used is reported as not processed
    /// </summary>
    /// <param name="hasLogger">Is a logger available?</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SessionProcessorUnexpectedDataObjectIsNotProcessed(bool hasLogger)
    {
        using (var serviceProvider = CreateServiceProvider(hasLogger))
        {
            var processor = new SessionProcessor(serviceProvider, CreatePacketHeader(PacketTypes.Session), CreateGameInfo());

            var isProcessed = processor.Process(new object(), CreateSessionRuntimeData());

            Assert.IsFalse(isProcessed, "An unexpected data object must not be reported as processed!");
        }
    }

    #endregion // Test methods
}