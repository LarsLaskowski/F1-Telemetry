using System.Globalization;

using F1Server.Core.Enumerations;
using F1Server.Core.Interfaces;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Data;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Processors;
using F1Server.Service.Runtime;
using F1Server.Tests.Data;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests.Processors;

/// <summary>
/// Class to test the lap data processor class
/// </summary>
[TestClass]
public class LapDataProcessorTests
{
    #region Constants

    /// <summary>
    /// Database id of the test session
    /// </summary>
    private const long SessionDbId = 450100;

    /// <summary>
    /// Current lap time of the synthetic lap in milliseconds
    /// </summary>
    private const uint CurrentLapTimeMs = 90500;

    /// <summary>
    /// Last lap time of the synthetic lap in milliseconds
    /// </summary>
    private const uint LastLapTimeMs = 91000;

    /// <summary>
    /// Sector 1 time of the synthetic lap in milliseconds
    /// </summary>
    private const uint Sector1TimeMs = 30250;

    /// <summary>
    /// Sector 2 time of the synthetic lap in milliseconds
    /// </summary>
    private const uint Sector2TimeMs = 30500;

    /// <summary>
    /// Millisecond part of sector 2 of the packets with minute parts (1 min + 2 000 ms)
    /// </summary>
    private const ushort MinutesSector2Ms = 2000;

    /// <summary>
    /// Combined sector 2 time in milliseconds of the packets with minute parts (1 min + 2 000 ms = 62 000 ms)
    /// </summary>
    private const uint MinutesSector2Combined = 62000;

    /// <summary>
    /// Last lap time in milliseconds of the lap with a sector 1 of one minute and 5 100 ms
    /// </summary>
    private const uint MinutesLastLapTimeMs = 157100;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a recordable session runtime data object
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="sessionType">Session type</param>
    /// <returns>Session runtime data</returns>
    private static SessionRuntimeData CreateSessionRuntimeData(int gameVersion, SessionType sessionType)
    {
        return new SessionRuntimeData(gameVersion, (ulong)SessionDbId, sessionType)
               {
                   HasParticipants = true,
                   IsRecordable = true,
                   SessionDbId = SessionDbId,
                   CurrentSession = new LiveSessionData
                                    {
                                        DbId = SessionDbId,
                                        SessionGameId = (ulong)SessionDbId,
                                        SessionType = sessionType
                                    }
               };
    }

    /// <summary>
    /// Creates a participant with live data and registers it at car index 0
    /// </summary>
    /// <param name="sessionRuntimeData">Session runtime data</param>
    /// <param name="participantDbId">Database id of the participant</param>
    /// <returns>Participant runtime data</returns>
    private static ParticipantRuntimeData AddParticipant(SessionRuntimeData sessionRuntimeData, long participantDbId)
    {
        var participantRuntimeData = new ParticipantRuntimeData(sessionRuntimeData)
                                     {
                                         IsValidObject = true,
                                         ParticipantDbId = participantDbId,
                                         LiveData = new LiveDriverData
                                                    {
                                                        ArrayIndex = 0
                                                    }
                                     };

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(0, participantRuntimeData), "Participant runtime data could not be registered!");

        return participantRuntimeData;
    }

    /// <summary>
    /// Creates a F1 2025 lap data packet with the given lap information on car index 0
    /// </summary>
    /// <param name="lapNumber">Current lap number</param>
    /// <param name="driverStatus">Driver status</param>
    /// <param name="lapDistance">Lap distance</param>
    /// <param name="lastLapTime">Last lap time in milliseconds</param>
    /// <returns>Lap data packet</returns>
    private static LapData CreateLapData2025(ushort lapNumber, DriverStatus driverStatus, float lapDistance, uint lastLapTime)
    {
        var lapDataComplete = new LapDataComplete2025();

        lapDataComplete.LapData[0] = new LapData2025
                                     {
                                         CurrentLapNumber = lapNumber,
                                         CurrentDriverStatus = driverStatus,
                                         CurrentSector = Sector.Sector1,
                                         LapDistance = lapDistance,
                                         CarPosition = 3,
                                         GridPosition = 4,
                                         CurrentLapTime = CurrentLapTimeMs,
                                         LastLapTime = lastLapTime,
                                         Sector1Time = (ushort)Sector1TimeMs,
                                         Sector2Time = (ushort)Sector2TimeMs
                                     };

        return CreateLapData(2025, lapDataComplete);
    }

    /// <summary>
    /// Creates a lap data packet with a flying lap on car index 0 for the given game version
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <returns>Lap data packet</returns>
    private static LapData CreateFlyingLapData(int gameVersion)
    {
        ILapDataComplete lapDataComplete = gameVersion switch
                                           {
                                               2019 => new LapDataComplete2019(),
                                               2020 => new LapDataComplete2020(),
                                               2021 => new LapDataComplete2021(),
                                               2022 => new LapDataComplete2022(),
                                               2023 => new LapDataComplete2023(),
                                               2024 => new LapDataComplete2024(),
                                               2026 => new LapDataComplete2026(),
                                               _ => new LapDataComplete2025()
                                           };

        lapDataComplete.LapData[0] = gameVersion switch
                                     {
                                         2019 => new LapData2019
                                                 {
                                                     CurrentLapNumber = 1,
                                                     CurrentDriverStatus = DriverStatus.FlyingLap,
                                                     CurrentLapTime = CurrentLapTimeMs / 1000f,
                                                     Sector1Time = Sector1TimeMs / 1000f,
                                                     Sector2Time = Sector2TimeMs / 1000f
                                                 },
                                         2020 => new LapData2020
                                                 {
                                                     CurrentLapNumber = 1,
                                                     CurrentDriverStatus = DriverStatus.FlyingLap,
                                                     CurrentLapTime = CurrentLapTimeMs / 1000f,
                                                     Sector1Time = (ushort)Sector1TimeMs,
                                                     Sector2Time = (ushort)Sector2TimeMs
                                                 },
                                         2021 => new LapData2021
                                                 {
                                                     CurrentLapNumber = 1,
                                                     CurrentDriverStatus = DriverStatus.FlyingLap,
                                                     CurrentLapTime = CurrentLapTimeMs,
                                                     Sector1Time = (ushort)Sector1TimeMs,
                                                     Sector2Time = (ushort)Sector2TimeMs
                                                 },
                                         2022 => new LapData2022
                                                 {
                                                     CurrentLapNumber = 1,
                                                     CurrentDriverStatus = DriverStatus.FlyingLap,
                                                     CurrentLapTime = CurrentLapTimeMs,
                                                     Sector1Time = (ushort)Sector1TimeMs,
                                                     Sector2Time = (ushort)Sector2TimeMs
                                                 },
                                         2023 => new LapData2023
                                                 {
                                                     CurrentLapNumber = 1,
                                                     CurrentDriverStatus = DriverStatus.FlyingLap,
                                                     CurrentLapTime = CurrentLapTimeMs,
                                                     Sector1Time = (ushort)Sector1TimeMs,
                                                     Sector2Time = (ushort)Sector2TimeMs
                                                 },
                                         2024 => new LapData2024
                                                 {
                                                     CurrentLapNumber = 1,
                                                     CurrentDriverStatus = DriverStatus.FlyingLap,
                                                     CurrentLapTime = CurrentLapTimeMs,
                                                     Sector1Time = (ushort)Sector1TimeMs,
                                                     Sector2Time = (ushort)Sector2TimeMs
                                                 },
                                         2026 => new LapData2026
                                                 {
                                                     CurrentLapNumber = 1,
                                                     CurrentDriverStatus = DriverStatus.FlyingLap,
                                                     CurrentLapTime = CurrentLapTimeMs,
                                                     Sector1Time = (ushort)Sector1TimeMs,
                                                     Sector2Time = (ushort)Sector2TimeMs
                                                 },
                                         _ => new LapData2025
                                              {
                                                  CurrentLapNumber = 1,
                                                  CurrentDriverStatus = DriverStatus.FlyingLap,
                                                  CurrentLapTime = CurrentLapTimeMs,
                                                  Sector1Time = (ushort)Sector1TimeMs,
                                                  Sector2Time = (ushort)Sector2TimeMs
                                              }
                                     };

        return CreateLapData(gameVersion, lapDataComplete);
    }

    /// <summary>
    /// Creates a lap data packet of F1 2023 or later with a flying lap on car index 0 whose sector 1 is sent as
    /// minute part and millisecond part and whose sector 2 is 1 min + 2 000 ms
    /// </summary>
    /// <param name="gameVersion">Game version (2023 to 2026)</param>
    /// <param name="lapNumber">Current lap number</param>
    /// <param name="lastLapTime">Last lap time in milliseconds</param>
    /// <param name="sector1">Minute part and millisecond part of sector 1</param>
    /// <returns>Lap data packet</returns>
    private static LapData CreateSectorMinutesLapData(int gameVersion, ushort lapNumber, uint lastLapTime, (ushort Minutes, ushort Milliseconds) sector1)
    {
        ILapDataComplete lapDataComplete = gameVersion switch
                                           {
                                               2023 => new LapDataComplete2023(),
                                               2024 => new LapDataComplete2024(),
                                               2026 => new LapDataComplete2026(),
                                               _ => new LapDataComplete2025()
                                           };

        var lap = gameVersion switch
                  {
                      2023 => new LapData2023(),
                      2024 => new LapData2024(),
                      2026 => new LapData2026(),
                      _ => new LapData2025()
                  };

        lap.CurrentLapNumber = lapNumber;
        lap.CurrentDriverStatus = DriverStatus.FlyingLap;
        lap.LastLapTime = lastLapTime;
        lap.Sector1Time = sector1.Milliseconds;
        lap.Sector1TimeMinutes = sector1.Minutes;
        lap.Sector2Time = MinutesSector2Ms;
        lap.Sector2TimeMinutes = 1;

        lapDataComplete.LapData[0] = lap;

        return CreateLapData(gameVersion, lapDataComplete);
    }

    /// <summary>
    /// Creates a lap data packet object
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="lapDataComplete">Lap data of all cars</param>
    /// <returns>Lap data packet</returns>
    private static LapData CreateLapData(int gameVersion, ILapDataComplete lapDataComplete)
    {
        var packetHeader = new PacketHeader
                           {
                               GameVersion = (ushort)gameVersion,
                               PacketType = PacketTypes.LapData,
                               UniqueSessionId = (ulong)SessionDbId,
                               FrameIdentifier = 100
                           };

        return new LapData(packetHeader, lapDataComplete);
    }

    /// <summary>
    /// Creates a lap data processor
    /// </summary>
    /// <param name="lapData">Lap data packet</param>
    /// <returns>Lap data processor</returns>
    private static LapDataProcessor CreateProcessor(LapData lapData)
    {
        return new LapDataProcessor(TestData.ServiceProvider,
                                    lapData.PacketHeader,
                                    new LiveGameData
                                    {
                                        GameVersion = lapData.PacketHeader.GameVersion
                                    });
    }

    /// <summary>
    /// Creates a lap data processor using the given telemetry writer
    /// </summary>
    /// <param name="lapData">Lap data packet</param>
    /// <param name="telemetryWriter">Telemetry writer</param>
    /// <returns>Lap data processor</returns>
    private static LapDataProcessor CreateProcessor(LapData lapData, RecordingTelemetryWriter telemetryWriter)
    {
        var services = new ServiceCollection();

        services.AddSingleton(new F1ServerApplicationData
                              {
                                  TelemetryWriter = telemetryWriter
                              });

        return new LapDataProcessor(services.BuildServiceProvider(),
                                    lapData.PacketHeader,
                                    new LiveGameData
                                    {
                                        GameVersion = lapData.PacketHeader.GameVersion
                                    });
    }

    /// <summary>
    /// Parses a comma separated list of driver indices; an empty text gives an empty list
    /// </summary>
    /// <param name="text">Text such as <c>1,0</c></param>
    /// <returns>Time table</returns>
    private static List<int> ParseTimeTable(string text)
    {
        return [
                   .. text.Split(',', StringSplitOptions.RemoveEmptyEntries)
                          .Select(int.Parse)
               ];
    }

    /// <summary>
    /// Parses live drivers written as <c>arrayIndex:carPosition</c> separated by semicolons
    /// </summary>
    /// <param name="text">Text such as <c>0:2;1:1</c></param>
    /// <returns>Live drivers</returns>
    private static List<ILiveDriverData> ParseDrivers(string text)
    {
        var drivers = new List<ILiveDriverData>();

        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split(':');

            drivers.Add(new LiveDriverData
                        {
                            ArrayIndex = int.Parse(parts[0], CultureInfo.InvariantCulture),
                            CarPosition = int.Parse(parts[1], CultureInfo.InvariantCulture)
                        });
        }

        return drivers;
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// A data object that is no lap data packet is ignored without reporting an error
    /// </summary>
    [TestMethod]
    public void LapDataProcessorUnexpectedDataObjectReturnsTrue()
    {
        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);
        var lapDataProcessor = CreateProcessor(lapData);

        var isProcessed = lapDataProcessor.Process(new object(), CreateSessionRuntimeData(2025, SessionType.Practice1));

        Assert.IsTrue(isProcessed, "An unexpected data object should be ignored without an error!");
        Assert.AreEqual(string.Empty, lapDataProcessor.LastException, "Ignoring an unexpected data object must not record an exception!");
    }

    /// <summary>
    /// A lap data packet of a session that is not recordable is ignored
    /// </summary>
    [TestMethod]
    public void LapDataProcessorNotRecordableSessionDoesNotUpdateSession()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        sessionRuntimeData.IsRecordable = false;
        sessionRuntimeData.CurrentSession.CurrentCarsOnTrack = 7;

        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "A lap data packet of a not recordable session should be ignored without an error!");
        Assert.AreEqual(7, sessionRuntimeData.CurrentSession.CurrentCarsOnTrack, "The session information must not be updated for a not recordable session!");
    }

    /// <summary>
    /// A lap data packet of a finished session is ignored
    /// </summary>
    [TestMethod]
    public void LapDataProcessorFinishedSessionDoesNotUpdateSession()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);

        sessionRuntimeData.CurrentSession.IsFinished = true;
        sessionRuntimeData.CurrentSession.CurrentCarsOnTrack = 7;

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "A lap data packet of a finished session should be ignored without an error!");
        Assert.AreEqual(7, sessionRuntimeData.CurrentSession.CurrentCarsOnTrack, "The session information must not be updated for a finished session!");
    }

    /// <summary>
    /// A lap data packet without registered participants does not update the session information
    /// </summary>
    [TestMethod]
    public void LapDataProcessorWithoutParticipantsDoesNotUpdateSession()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        sessionRuntimeData.HasParticipants = false;
        sessionRuntimeData.CurrentSession.CurrentCarsOnTrack = 7;

        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "A lap data packet without participants should be processed without an error!");
        Assert.AreEqual(7, sessionRuntimeData.CurrentSession.CurrentCarsOnTrack, "The session information must not be updated without participants!");
    }

    /// <summary>
    /// An error while processing a lap is reported as failed processing with the exception
    /// </summary>
    [TestMethod]
    public void LapDataProcessorMissingLapEntryReturnsFalse()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        AddParticipant(sessionRuntimeData, 450101);

        var lapDataComplete = new LapDataComplete2025();

        lapDataComplete.LapData[0] = null!;

        var lapData = CreateLapData(2025, lapDataComplete);
        var lapDataProcessor = CreateProcessor(lapData);

        var isProcessed = lapDataProcessor.Process(lapData, sessionRuntimeData);

        Assert.IsFalse(isProcessed, "A missing lap entry of a registered participant should fail the processing!");
        Assert.IsFalse(string.IsNullOrEmpty(lapDataProcessor.LastException), "The processing error should be recorded as last exception!");
    }

    /// <summary>
    /// An error while processing a lap records the type name of the exception
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void LapDataProcessorMissingLapEntryRecordsExceptionType()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        AddParticipant(sessionRuntimeData, 450101);

        var lapDataComplete = new LapDataComplete2025();

        lapDataComplete.LapData[0] = null!;

        var lapData = CreateLapData(2025, lapDataComplete);
        var lapDataProcessor = CreateProcessor(lapData);

        lapDataProcessor.Process(lapData, sessionRuntimeData);

        Assert.AreEqual("NullReferenceException", lapDataProcessor.LastExceptionType, "The exception type of the failed lap must be recorded!");
    }

    /// <summary>
    /// A successful processing after a failure clears the recorded exception type
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void LapDataProcessorSuccessAfterFailureClearsExceptionType()
    {
        var failingSessionData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        AddParticipant(failingSessionData, 450101);

        var lapDataComplete = new LapDataComplete2025();

        lapDataComplete.LapData[0] = null!;

        var failingLapData = CreateLapData(2025, lapDataComplete);
        var lapDataProcessor = CreateProcessor(failingLapData);

        lapDataProcessor.Process(failingLapData, failingSessionData);

        Assert.AreEqual("NullReferenceException", lapDataProcessor.LastExceptionType, "The failure must be recorded first!");

        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        sessionRuntimeData.HasParticipants = false;

        var isProcessed = lapDataProcessor.Process(CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0), sessionRuntimeData);

        Assert.IsTrue(isProcessed, "The lap data without participants must be processed!");
        Assert.AreEqual(string.Empty, lapDataProcessor.LastExceptionType, "The exception type must be cleared by the next successful processing!");
        Assert.AreEqual(string.Empty, lapDataProcessor.LastException, "The exception text must be cleared by the next successful processing!");
    }

    /// <summary>
    /// The lap times of every supported game version are converted into the game independent live data
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="expectedLapsDriven">Expected number of driven laps after the first lap entity is created</param>
    [TestMethod]
    [DataRow(2019, 1)]
    [DataRow(2020, 1)]
    [DataRow(2021, 0)]
    [DataRow(2022, 0)]
    [DataRow(2023, 0)]
    [DataRow(2024, 0)]
    [DataRow(2025, 0)]
    [DataRow(2026, 0)]
    public void LapDataProcessorFlyingLapUpdatesLiveData(int gameVersion, int expectedLapsDriven)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450110 + gameVersion);
        var lapData = CreateFlyingLapData(gameVersion);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, $"F1 {gameVersion} lap data packet not correctly processed!");
        Assert.IsNotNull(participantRuntimeData.LiveData, "The live data of the participant should still be available!");
        Assert.AreEqual(CurrentLapTimeMs, participantRuntimeData.LiveData.CurrentLapTime, $"The current lap time of F1 {gameVersion} should be converted to milliseconds!");
        Assert.AreEqual(Sector1TimeMs, participantRuntimeData.LiveData.FastestSector1, $"The sector 1 time of F1 {gameVersion} should be the fastest sector 1 of the driver!");
        Assert.AreEqual(Sector2TimeMs, participantRuntimeData.LiveData.FastestSector2, $"The sector 2 time of F1 {gameVersion} should be the fastest sector 2 of the driver!");
        Assert.AreEqual(Sector1TimeMs, sessionRuntimeData.CurrentSession.FastestSector1, $"The sector 1 time of F1 {gameVersion} should be the fastest sector 1 of the session!");
        Assert.AreEqual(Sector2TimeMs, sessionRuntimeData.CurrentSession.FastestSector2, $"The sector 2 time of F1 {gameVersion} should be the fastest sector 2 of the session!");
        Assert.AreEqual(expectedLapsDriven, participantRuntimeData.LiveData.LapsDriven, $"The driven laps of F1 {gameVersion} are not counted as expected!");
        Assert.AreEqual(1, sessionRuntimeData.CurrentSession.CurrentCarsOnTrack, "The car on a flying lap should be counted as on track!");
        Assert.IsNotNull(participantRuntimeData.GetLap(1), "A lap entity should be started for the recordable lap!");
    }

    /// <summary>
    /// A sector 1 time with a minute part is converted to the combined milliseconds for the live data and the lap entity
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="minutes">Minute part of sector 1</param>
    /// <param name="milliseconds">Millisecond part of sector 1</param>
    /// <param name="expectedSector1">Expected sector 1 time in milliseconds</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(2023, 1, 5100, 65100u)]
    [DataRow(2024, 1, 5100, 65100u)]
    [DataRow(2025, 1, 5100, 65100u)]
    [DataRow(2026, 1, 5100, 65100u)]
    [DataRow(2023, 1, 0, 60000u)]
    [DataRow(2024, 1, 0, 60000u)]
    [DataRow(2025, 1, 0, 60000u)]
    [DataRow(2026, 1, 0, 60000u)]
    public void LapDataProcessorSectorWithMinutesUpdatesLiveData(int gameVersion, int minutes, int milliseconds, uint expectedSector1)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 704100 + gameVersion);
        var lapData = CreateSectorMinutesLapData(gameVersion, 1, 0, ((ushort)minutes, (ushort)milliseconds));

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, $"F1 {gameVersion} lap data packet not correctly processed!");
        Assert.IsNotNull(participantRuntimeData.LiveData, "The live data of the participant should still be available!");
        Assert.AreEqual(expectedSector1, participantRuntimeData.LiveData.FastestSector1, $"The sector 1 time of F1 {gameVersion} should include the minute part for the driver!");
        Assert.AreEqual(expectedSector1, sessionRuntimeData.CurrentSession.FastestSector1, $"The sector 1 time of F1 {gameVersion} should include the minute part for the session!");
        Assert.AreEqual(MinutesSector2Combined, participantRuntimeData.LiveData.FastestSector2, $"The sector 2 time of F1 {gameVersion} should include the minute part for the driver!");
        Assert.AreEqual(MinutesSector2Combined, sessionRuntimeData.CurrentSession.FastestSector2, $"The sector 2 time of F1 {gameVersion} should include the minute part for the session!");

        var lapEntity = participantRuntimeData.GetLap(1);

        Assert.IsNotNull(lapEntity, "A lap entity should be started for the recordable lap!");
        Assert.AreEqual(expectedSector1, lapEntity.Sector1Time, $"The sector 1 time of the lap entity of F1 {gameVersion} should include the minute part!");
        Assert.AreEqual(MinutesSector2Combined, lapEntity.Sector2Time, $"The sector 2 time of the lap entity of F1 {gameVersion} should include the minute part!");
    }

    /// <summary>
    /// A faster sector 1 without a minute part replaces an earlier sector 1 time of more than one minute
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void LapDataProcessorFasterSectorAfterSectorWithMinutesIsFastest(int gameVersion)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 704110 + gameVersion);
        var slowLapData = CreateSectorMinutesLapData(gameVersion, 1, 0, (1, 5100));
        var fastLapData = CreateSectorMinutesLapData(gameVersion, 1, 0, (0, 30000));
        var processor = CreateProcessor(slowLapData);

        Assert.IsTrue(processor.Process(slowLapData, sessionRuntimeData), $"F1 {gameVersion} slow lap data packet not correctly processed!");
        Assert.IsTrue(processor.Process(fastLapData, sessionRuntimeData), $"F1 {gameVersion} fast lap data packet not correctly processed!");
        Assert.IsNotNull(participantRuntimeData.LiveData, "The live data of the participant should still be available!");
        Assert.AreEqual(30000u, participantRuntimeData.LiveData.FastestSector1, $"The faster sector 1 of F1 {gameVersion} should be the fastest one of the driver!");
        Assert.AreEqual(30000u, sessionRuntimeData.CurrentSession.FastestSector1, $"The faster sector 1 of F1 {gameVersion} should be the fastest one of the session!");
    }

    /// <summary>
    /// The sector 3 time of a lap finished by the next lap data packet is derived from the combined sector 1 time
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void LapDataProcessorFinishedLapWithSectorMinutesHasCorrectSectorThree(int gameVersion)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(gameVersion, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 704120 + gameVersion);
        var runningLapData = CreateSectorMinutesLapData(gameVersion, 1, 0, (1, 5100));
        var nextLapData = CreateSectorMinutesLapData(gameVersion, 2, MinutesLastLapTimeMs, (0, 0));
        var processor = CreateProcessor(runningLapData);

        Assert.IsTrue(processor.Process(runningLapData, sessionRuntimeData), $"F1 {gameVersion} running lap data packet not correctly processed!");

        var lapEntity = participantRuntimeData.GetLap(1);

        Assert.IsNotNull(lapEntity, "A lap entity should be started for the recordable lap!");
        Assert.IsTrue(processor.Process(nextLapData, sessionRuntimeData), $"F1 {gameVersion} next lap data packet not correctly processed!");
        Assert.AreEqual(65100u, lapEntity.Sector1Time, $"The sector 1 time of the lap of F1 {gameVersion} should include the minute part!");
        Assert.AreEqual(MinutesLastLapTimeMs - 65100u - MinutesSector2Combined, lapEntity.Sector3Time, $"The sector 3 time of F1 {gameVersion} should be the lap time minus the combined sector 1 and sector 2 time!");
        Assert.IsTrue(lapEntity.IsCompleted, $"The lap of F1 {gameVersion} should be completed!");
    }

    /// <summary>
    /// An unsupported game version does not provide any lap times
    /// </summary>
    [TestMethod]
    public void LapDataProcessorUnknownGameVersionHasNoLapTimes()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2018, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450130);
        var lapData = CreateFlyingLapData(2018);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet of an unknown game version should be processed without an error!");
        Assert.IsNotNull(participantRuntimeData.LiveData, "The live data of the participant should still be available!");
        Assert.AreEqual(0u, participantRuntimeData.LiveData.CurrentLapTime, "An unknown game version must not provide a current lap time!");
        Assert.AreEqual(0u, sessionRuntimeData.CurrentSession.FastestSector1, "An unknown game version must not provide sector times!");
    }

    /// <summary>
    /// The driver status decides depending on the session type whether a lap is recordable
    /// </summary>
    /// <param name="sessionType">Session type</param>
    /// <param name="driverStatus">Driver status</param>
    /// <param name="lapNumber">Current lap number</param>
    /// <param name="expectedIsRecordable">Expected recordable state</param>
    /// <param name="expectedCarsOnTrack">Expected number of cars on track</param>
    [TestMethod]
    [DataRow(SessionType.Race, DriverStatus.InLap, (ushort)1, true, 1)]
    [DataRow(SessionType.Race2, DriverStatus.OutLap, (ushort)1, true, 1)]
    [DataRow(SessionType.Race3, DriverStatus.OnTrack, (ushort)1, true, 1)]
    [DataRow(SessionType.Race, DriverStatus.InGarage, (ushort)1, false, 0)]
    [DataRow(SessionType.Race, DriverStatus.FlyingLap, (ushort)1, false, 1)]
    [DataRow(SessionType.Race, DriverStatus.FlyingLap, (ushort)60, false, 1)]
    [DataRow(SessionType.Practice1, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.Practice2, DriverStatus.OnTrack, (ushort)1, false, 1)]
    [DataRow(SessionType.Practice3, DriverStatus.InLap, (ushort)1, false, 1)]
    [DataRow(SessionType.ShortPractice, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.Qualifying1, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.Qualifying2, DriverStatus.OutLap, (ushort)1, false, 1)]
    [DataRow(SessionType.Qualifying3, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.ShortQualifying, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.OneShotQualifying, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.SprintShootout1, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.SprintShootout2, DriverStatus.InLap, (ushort)1, false, 1)]
    [DataRow(SessionType.SprintShootout3, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.ShortSprintShootout, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.OneShotSprintShootout, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.TimeTrial, DriverStatus.FlyingLap, (ushort)1, true, 1)]
    [DataRow(SessionType.TimeTrial, DriverStatus.OnTrack, (ushort)1, true, 1)]
    [DataRow(SessionType.TimeTrial, DriverStatus.InLap, (ushort)1, false, 1)]
    [DataRow(SessionType.Unknown, DriverStatus.FlyingLap, (ushort)1, false, 1)]
    public void LapDataProcessorDriverStatusDecidesRecordableLap(SessionType sessionType, DriverStatus driverStatus, ushort lapNumber, bool expectedIsRecordable, int expectedCarsOnTrack)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, sessionType);

        sessionRuntimeData.TotalLaps = 50;

        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450140);
        var lapData = CreateLapData2025(lapNumber, driverStatus, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreEqual(expectedIsRecordable, participantRuntimeData.IsOnRecordableLap, $"The recordable state for {driverStatus} in {sessionType} is not as expected!");
        Assert.AreEqual(expectedCarsOnTrack, sessionRuntimeData.CurrentSession.CurrentCarsOnTrack, $"The cars on track for {driverStatus} in {sessionType} are not as expected!");
        Assert.AreEqual(driverStatus, participantRuntimeData.CurrentStatus, "The driver status of the packet should be stored at the participant!");
    }

    /// <summary>
    /// A new lap number completes the previous lap with its lap time and starts the next lap
    /// </summary>
    [TestMethod]
    public void LapDataProcessorNewLapNumberCompletesPreviousLap()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450150);

        participantRuntimeData.IsHumanDriver = true;
        participantRuntimeData.IsOnRecordableLap = true;
        participantRuntimeData.CurrentLapNumber = 1;
        participantRuntimeData.CurrentPacketLapNumber = 1;
        participantRuntimeData.LastLapDistance = 5000;

        Assert.IsTrue(participantRuntimeData.AddLap(new LapEntity
                                                    {
                                                        LapNumber = 1,
                                                        SessionId = SessionDbId,
                                                        ParticipantId = 450150,
                                                        Sector1Time = Sector1TimeMs,
                                                        Sector2Time = Sector2TimeMs
                                                    }),
                      "The previous lap could not be added!");

        var lapData = CreateLapData2025(2, DriverStatus.OnTrack, 10, LastLapTimeMs);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreEqual(LastLapTimeMs, participantRuntimeData.LastLapTime, "The last lap time should be taken from the packet!");
        Assert.AreEqual(1, participantRuntimeData.LastLapTimeNumber, "The last lap time should belong to the previous lap!");
        Assert.IsNull(participantRuntimeData.GetLap(1), "The completed previous lap should no longer be an unfinished lap!");
        Assert.IsNotNull(participantRuntimeData.GetLap(2), "The next lap should be started!");
        Assert.AreEqual((ushort)2, participantRuntimeData.CurrentLapNumber, "The current lap number should be taken from the packet!");
        Assert.IsTrue(participantRuntimeData.IsNewTelemetry, "A new lap should request a new telemetry buffer!");
    }

    /// <summary>
    /// A previous lap without sector times keeps its lap time but is not completed
    /// </summary>
    [TestMethod]
    public void LapDataProcessorPreviousLapWithoutSectorsIsNotCompleted()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450160);

        participantRuntimeData.IsOnRecordableLap = true;
        participantRuntimeData.CurrentLapNumber = 1;
        participantRuntimeData.CurrentPacketLapNumber = 1;

        var previousLap = new LapEntity
                          {
                              LapNumber = 1,
                              SessionId = SessionDbId,
                              ParticipantId = 450160
                          };

        Assert.IsTrue(participantRuntimeData.AddLap(previousLap), "The previous lap could not be added!");

        var lapData = CreateLapData2025(2, DriverStatus.OnTrack, 10, LastLapTimeMs);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreSame(previousLap, participantRuntimeData.GetLap(1), "The previous lap without sector times should stay an unfinished lap!");
        Assert.AreEqual(LastLapTimeMs, previousLap.LapTime, "The lap time should be stored at the previous lap!");
        Assert.IsFalse(previousLap.IsCompleted, "A lap without sector times must not be completed!");
    }

    /// <summary>
    /// A lap distance reset with an unchanged lap number moves the participant to the next lap
    /// </summary>
    [TestMethod]
    public void LapDataProcessorLapDistanceResetMovesToNextLap()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450170);

        participantRuntimeData.IsOnRecordableLap = true;
        participantRuntimeData.CurrentLapNumber = 1;
        participantRuntimeData.CurrentPacketLapNumber = 1;
        participantRuntimeData.LastLapDistance = 5000;

        Assert.IsTrue(participantRuntimeData.AddLap(new LapEntity
                                                    {
                                                        LapNumber = 1,
                                                        SessionId = SessionDbId,
                                                        ParticipantId = 450170,
                                                        Sector1Time = Sector1TimeMs,
                                                        Sector2Time = Sector2TimeMs
                                                    }),
                      "The previous lap could not be added!");

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 10, LastLapTimeMs);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.IsTrue(participantRuntimeData.IsOnNextLap, "The participant should be marked as being on the next lap!");
        Assert.AreEqual((ushort)2, participantRuntimeData.CurrentLapNumber, "The lap number should be increased although the packet still reports the old lap!");
        Assert.IsNotNull(participantRuntimeData.GetLap(2), "The next lap should be started!");
    }

    /// <summary>
    /// The next lap marker is reset as soon as the packet reports the expected lap number
    /// </summary>
    [TestMethod]
    public void LapDataProcessorMatchingLapNumberResetsNextLapMarker()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450180);

        participantRuntimeData.IsOnNextLap = true;
        participantRuntimeData.CurrentLapNumber = 2;
        participantRuntimeData.CurrentPacketLapNumber = 1;

        var lapData = CreateLapData2025(2, DriverStatus.InLap, 10, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.IsFalse(participantRuntimeData.IsOnNextLap, "The next lap marker should be reset once the packet reports the expected lap number!");
    }

    /// <summary>
    /// Leaving the track during a recordable lap removes the started lap and its telemetry
    /// </summary>
    [TestMethod]
    public void LapDataProcessorLeavingTrackRemovesStartedLap()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450190);

        participantRuntimeData.IsOnRecordableLap = true;
        participantRuntimeData.CarIsOnTrack = true;
        participantRuntimeData.CurrentLapNumber = 3;
        participantRuntimeData.CurrentPacketLapNumber = 3;
        participantRuntimeData.LastLapSector = Sector.Sector1;

        Assert.IsTrue(participantRuntimeData.AddLap(new LapEntity
                                                    {
                                                        LapNumber = 3,
                                                        SessionId = SessionDbId,
                                                        ParticipantId = 450190
                                                    }),
                      "The started lap could not be added!");

        participantRuntimeData.AddTelemetryData(3, new CarTelemetryEntity());

        var lapData = CreateLapData2025(3, DriverStatus.InGarage, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.IsFalse(participantRuntimeData.IsOnRecordableLap, "A car in the garage must not be on a recordable lap!");
        Assert.IsNull(participantRuntimeData.GetLap(3), "The started lap should be removed after leaving the track!");
        Assert.IsFalse(participantRuntimeData.ClearTelemetryData(3), "The buffered telemetry of the started lap should already be cleared!");
        Assert.AreEqual(Sector.Unknown, participantRuntimeData.LastLapSector, "The sector of a not recordable lap should be unknown!");
        Assert.AreEqual(0, sessionRuntimeData.CurrentSession.CurrentCarsOnTrack, "A car in the garage must not be counted as on track!");
    }

    /// <summary>
    /// Without any lap times the time table is built from the grid positions
    /// </summary>
    [TestMethod]
    public void LapDataProcessorGridPositionsBuildTimeTable()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0,
                                                          GridPosition = 2,
                                                          CarPosition = 1
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 1,
                                                          GridPosition = 1,
                                                          CarPosition = 2
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 2
                                                      });

        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreSequenceEqual(new List<int>
                                {
                                    1,
                                    0
                                },
                                sessionRuntimeData.CurrentSession.TimeTable,
                                "The time table should be ordered by grid position and skip drivers without one!");
    }

    /// <summary>
    /// In a race the time table follows the current car positions, even if it was already filled
    /// </summary>
    [TestMethod]
    public void LapDataProcessorRaceCarPositionsUpdateExistingTimeTable()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0,
                                                          CarPosition = 2
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 1,
                                                          CarPosition = 1
                                                      });
        sessionRuntimeData.CurrentSession.TimeTable = [0, 1];

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreSequenceEqual(new List<int>
                                {
                                    1,
                                    0
                                },
                                sessionRuntimeData.CurrentSession.TimeTable,
                                "The time table of a race should follow the current car position!");
    }

    /// <summary>
    /// In a race the time table list is not replaced while the car positions stay the same
    /// </summary>
    [TestMethod]
    public void LapDataProcessorRaceUnchangedCarPositionsKeepTimeTableInstance()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0,
                                                          CarPosition = 2
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 1,
                                                          CarPosition = 1
                                                      });

        var existingTimeTable = new List<int>
                                {
                                    1,
                                    0
                                };

        sessionRuntimeData.CurrentSession.TimeTable = existingTimeTable;

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreSame(existingTimeTable, sessionRuntimeData.CurrentSession.TimeTable, "The time table should not be replaced when the order did not change!");
    }

    /// <summary>
    /// In a race without any positions the time table stays empty
    /// </summary>
    [TestMethod]
    public void LapDataProcessorRaceWithoutPositionsKeepTimeTableEmpty()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0
                                                      });

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.IsEmpty(sessionRuntimeData.CurrentSession.TimeTable, "The time table of a race should stay empty without any positions!");
    }

    /// <summary>
    /// Without lap times and grid positions the time table is built from the car positions
    /// </summary>
    [TestMethod]
    public void LapDataProcessorCarPositionsBuildTimeTable()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0,
                                                          CarPosition = 2
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 1,
                                                          CarPosition = 1
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 2
                                                      });

        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreSequenceEqual(new List<int>
                                {
                                    1,
                                    0
                                },
                                sessionRuntimeData.CurrentSession.TimeTable,
                                "The time table should be ordered by car position and skip drivers without one!");
    }

    /// <summary>
    /// Without lap times, grid positions and car positions the time table stays empty
    /// </summary>
    [TestMethod]
    public void LapDataProcessorNoPositionsKeepTimeTableEmpty()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0
                                                      });

        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.IsEmpty(sessionRuntimeData.CurrentSession.TimeTable, "The time table should stay empty without any positions!");
    }

    /// <summary>
    /// Only faster sector times replace the stored fastest sector times of the driver and the session
    /// </summary>
    /// <param name="driverFastestSector">Fastest sector time of the driver before processing</param>
    /// <param name="sessionFastestSector">Fastest sector time of the session before processing</param>
    /// <param name="expectedDriverFastestSector1">Expected fastest sector 1 time of the driver</param>
    /// <param name="expectedSessionFastestSector1">Expected fastest sector 1 time of the session</param>
    /// <param name="expectedSessionFastestDriver">Expected array index of the fastest driver of the session</param>
    [TestMethod]
    [DataRow(20000u, 20000u, 20000u, 20000u, 5)]
    [DataRow(40000u, 20000u, Sector1TimeMs, 20000u, 5)]
    [DataRow(40000u, 40000u, Sector1TimeMs, Sector1TimeMs, 0)]
    public void LapDataProcessorFasterSectorReplacesFastestSector(uint driverFastestSector, uint sessionFastestSector, uint expectedDriverFastestSector1, uint expectedSessionFastestSector1, int expectedSessionFastestDriver)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        sessionRuntimeData.CurrentSession.FastestSector1 = sessionFastestSector;
        sessionRuntimeData.CurrentSession.FastestSector1Driver = 5;
        sessionRuntimeData.CurrentSession.FastestSector2 = sessionFastestSector;
        sessionRuntimeData.CurrentSession.FastestSector2Driver = 5;

        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450200);

        Assert.IsNotNull(participantRuntimeData.LiveData, "The live data of the participant should be available!");

        participantRuntimeData.LiveData.FastestSector1 = driverFastestSector;
        participantRuntimeData.LiveData.FastestSector2 = driverFastestSector;

        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreEqual(expectedDriverFastestSector1, participantRuntimeData.LiveData.FastestSector1, "The fastest sector 1 of the driver is not as expected!");
        Assert.AreEqual(expectedSessionFastestSector1, sessionRuntimeData.CurrentSession.FastestSector1, "The fastest sector 1 of the session is not as expected!");
        Assert.AreEqual(expectedSessionFastestDriver, sessionRuntimeData.CurrentSession.FastestSector1Driver, "The fastest sector 1 driver of the session is not as expected!");
        Assert.AreEqual(expectedSessionFastestDriver, sessionRuntimeData.CurrentSession.FastestSector2Driver, "The fastest sector 2 driver of the session is not as expected!");
    }

    /// <summary>
    /// The lap and session data of a human driver are published to the telemetry writer
    /// </summary>
    [TestMethod]
    public void LapDataProcessorHumanDriverPublishesTelemetry()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);
        var participantRuntimeData = AddParticipant(sessionRuntimeData, 450210);

        participantRuntimeData.IsHumanDriver = true;

        var telemetryWriter = new RecordingTelemetryWriter();
        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData, telemetryWriter).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreEqual(1, telemetryWriter.LapDataCount, "The lap data of the human driver should be published once!");
        Assert.AreEqual(1, telemetryWriter.SessionDataCount, "The session data of the human driver should be published once!");
    }

    /// <summary>
    /// The lap and session data of an AI driver are not published to the telemetry writer
    /// </summary>
    [TestMethod]
    public void LapDataProcessorAiDriverDoesNotPublishTelemetry()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Practice1);

        AddParticipant(sessionRuntimeData, 450220);

        var telemetryWriter = new RecordingTelemetryWriter();
        var lapData = CreateLapData2025(1, DriverStatus.FlyingLap, 100, 0);

        var isProcessed = CreateProcessor(lapData, telemetryWriter).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreEqual(0, telemetryWriter.LapDataCount, "The lap data of an AI driver must not be published!");
        Assert.AreEqual(0, telemetryWriter.SessionDataCount, "The session data of an AI driver must not be published!");
    }

    /// <summary>
    /// A time table that lists exactly the positioned drivers in ascending car position is in order
    /// </summary>
    /// <param name="timeTable">Time table entries</param>
    /// <param name="drivers">Drivers as <c>arrayIndex:carPosition</c></param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow("1,0", "0:2;1:1")]
    [DataRow("1,0", "0:2;1:1;2:0")]
    [DataRow("0", "0:1")]
    public void LapDataProcessorTimeTableInCarPositionOrderReturnsTrue(string timeTable, string drivers)
    {
        var isInOrder = LapDataProcessor.IsTimeTableInCarPositionOrder(ParseTimeTable(timeTable), ParseDrivers(drivers));

        Assert.IsTrue(isInOrder, "A time table in car position order must be recognized!");
    }

    /// <summary>
    /// Every deviation from the car position order is reported
    /// </summary>
    /// <param name="timeTable">Time table entries</param>
    /// <param name="drivers">Drivers as <c>arrayIndex:carPosition</c></param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow("0,1", "0:2;1:1")]
    [DataRow("0,1", "0:0;1:1")]
    [DataRow("0,1", "0:0;1:1;2:3")]
    [DataRow("1", "0:2;1:1")]
    [DataRow("0,5", "0:1;1:2")]
    [DataRow("0,1", "0:1;1:1")]
    [DataRow("", "0:1")]
    [DataRow("", "0:0")]
    [DataRow("0", "0:0")]
    public void LapDataProcessorTimeTableNotInCarPositionOrderReturnsFalse(string timeTable, string drivers)
    {
        var isInOrder = LapDataProcessor.IsTimeTableInCarPositionOrder(ParseTimeTable(timeTable), ParseDrivers(drivers));

        Assert.IsFalse(isInOrder, "A time table that deviates from the car position order must be reported!");
    }

    /// <summary>
    /// The order check allocates no managed memory, for a true and a false result
    /// </summary>
    /// <param name="timeTable">Time table entries</param>
    /// <param name="drivers">Drivers as <c>arrayIndex:carPosition</c></param>
    /// <param name="expected">Expected result</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow("1,0", "0:2;1:1;2:3;3:4", false)]
    [DataRow("1,0,2,3", "0:2;1:1;2:3;3:4", true)]
    public void LapDataProcessorTimeTableOrderCheckAllocatesNothing(string timeTable, string drivers, bool expected)
    {
        var timeTableList = ParseTimeTable(timeTable);
        var driverList = ParseDrivers(drivers);

        Assert.AreEqual(expected, LapDataProcessor.IsTimeTableInCarPositionOrder(timeTableList, driverList), "Warm-up call returned an unexpected result!");

        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = LapDataProcessor.IsTimeTableInCarPositionOrder(timeTableList, driverList);
        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.AreEqual(expected, result, "The order check returned an unexpected result!");
        Assert.AreEqual(0L, after - before, "The order check must not allocate managed memory!");
    }

    /// <summary>
    /// In a race a car whose position became 0 is removed from the time table
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void LapDataProcessorRaceCarWithoutPositionIsRemovedFromTimeTable()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0,
                                                          CarPosition = 0
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 1,
                                                          CarPosition = 1
                                                      });
        sessionRuntimeData.CurrentSession.TimeTable = [1, 0];

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreSequenceEqual(new List<int>
                                {
                                    1
                                },
                                sessionRuntimeData.CurrentSession.TimeTable,
                                "A car without a position must be removed from the time table!");
    }

    /// <summary>
    /// Every race session type follows the car positions and keeps the time table instance while they stay the same
    /// </summary>
    /// <param name="sessionType">Race session type</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(SessionType.Race2)]
    [DataRow(SessionType.Race3)]
    public void LapDataProcessorRaceSessionTypesFollowCarPositions(SessionType sessionType)
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, sessionType);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0,
                                                          CarPosition = 2
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 1,
                                                          CarPosition = 1
                                                      });
        sessionRuntimeData.CurrentSession.TimeTable = [0, 1];

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 100, 0);
        var processor = CreateProcessor(lapData);

        Assert.IsTrue(processor.Process(lapData, sessionRuntimeData), "Lap data packet not correctly processed!");
        Assert.AreSequenceEqual(new List<int>
                                {
                                    1,
                                    0
                                },
                                sessionRuntimeData.CurrentSession.TimeTable,
                                "The time table should follow the current car position!");

        var orderedTimeTable = sessionRuntimeData.CurrentSession.TimeTable;

        Assert.IsTrue(processor.Process(lapData, sessionRuntimeData), "Second lap data packet not correctly processed!");
        Assert.AreSame(orderedTimeTable, sessionRuntimeData.CurrentSession.TimeTable, "The time table should not be replaced when the order did not change!");
    }

    /// <summary>
    /// Two drivers sharing a car position keep the time table instance when it already lists them in that order
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void LapDataProcessorRaceSharedCarPositionKeepsTimeTableInstance()
    {
        var sessionRuntimeData = CreateSessionRuntimeData(2025, SessionType.Race);

        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 0,
                                                          CarPosition = 1
                                                      });
        sessionRuntimeData.CurrentSession.Drivers.Add(new LiveDriverData
                                                      {
                                                          ArrayIndex = 1,
                                                          CarPosition = 1
                                                      });

        var existingTimeTable = new List<int>
                                {
                                    0,
                                    1
                                };

        sessionRuntimeData.CurrentSession.TimeTable = existingTimeTable;

        var lapData = CreateLapData2025(1, DriverStatus.OnTrack, 100, 0);

        var isProcessed = CreateProcessor(lapData).Process(lapData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Lap data packet not correctly processed!");
        Assert.AreSame(existingTimeTable, sessionRuntimeData.CurrentSession.TimeTable, "The time table should not be replaced for drivers sharing a position!");
    }

    #endregion // Test methods
}