using System.Globalization;

using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Cache;
using F1Server.Service.Processors;
using F1Server.Service.Runtime;
using F1Server.Tests.Data;

namespace F1Server.Tests.Processors;

/// <summary>
/// Class to test the session history processor class
/// </summary>
[TestClass]
public class SessionHistoryProcessorTests
{
    #region Constants

    /// <summary>
    /// Unique game session id used by the tests in this class
    /// </summary>
    private const ulong TestSessionUniqueId = 419419419419UL;

    /// <summary>
    /// Unique game session id used by the unfinished lap test
    /// </summary>
    private const ulong TestSessionUniqueId2 = 419419419420UL;

    /// <summary>
    /// Car index of the test participant in the game packet arrays
    /// </summary>
    private const ushort TestCarIndex = 7;

    /// <summary>
    /// Car index of the test participant of the unfinished lap test
    /// </summary>
    private const ushort TestCarIndex2 = 8;

    /// <summary>
    /// Unique game session id used by the changed lap values test
    /// </summary>
    private const ulong TestSessionUniqueId3 = 419419419421UL;

    /// <summary>
    /// Car index of the test participant of the changed lap values test
    /// </summary>
    private const ushort TestCarIndex3 = 9;

    /// <summary>
    /// Unique game session id used by the inserted lap test
    /// </summary>
    private const ulong TestSessionUniqueId4 = 419419419422UL;

    /// <summary>
    /// Car index of the test participant of the inserted lap test
    /// </summary>
    private const ushort TestCarIndex4 = 10;

    /// <summary>
    /// Unique game session id used by the refreshed lap test
    /// </summary>
    private const ulong TestSessionUniqueId5 = 419419419423UL;

    /// <summary>
    /// Car index of the test participant of the refreshed lap test
    /// </summary>
    private const ushort TestCarIndex5 = 11;

    /// <summary>
    /// Unique game session id used by the race time table test
    /// </summary>
    private const ulong TestSessionUniqueId6 = 419419419424UL;

    /// <summary>
    /// Car index of the test participant of the race time table test
    /// </summary>
    private const ushort TestCarIndex6 = 12;

    /// <summary>
    /// Sector 3 sentinel time written directly to the database to detect an unwanted second update
    /// </summary>
    private const uint SentinelSector3Time = 12345;

    /// <summary>
    /// Lap time in milliseconds reported by the session history packet of the fastest lap cache tests
    /// </summary>
    private const uint HistoryLapTime = 90000;

    /// <summary>
    /// Lap time in milliseconds of the lap that is already stored before the session history packet is processed
    /// </summary>
    private const uint StoredLapTime = 92000;

    /// <summary>
    /// Reference lap time in milliseconds of the tracks created for the tests in this class
    /// </summary>
    private const uint ReferenceLapTime = 90000;

    /// <summary>
    /// Car index of the test participant of the minute part tests
    /// </summary>
    private const ushort MinutesCarIndex = 20;

    /// <summary>
    /// Sector 1 time in milliseconds of the minute part tests (1 min + 5 100 ms)
    /// </summary>
    private const uint MinutesSector1 = 65100;

    /// <summary>
    /// Sector 2 time in milliseconds of the minute part tests (1 min + 2 000 ms)
    /// </summary>
    private const uint MinutesSector2 = 62000;

    /// <summary>
    /// Sector 3 time in milliseconds of the minute part tests (1 min + 2 000 ms)
    /// </summary>
    private const uint MinutesSector3 = 62000;

    /// <summary>
    /// Lap time in milliseconds of the minute part tests, the sum of the three sectors
    /// </summary>
    private const uint MinutesLapTime = 189100;

    /// <summary>
    /// Format of a lap time
    /// </summary>
    private const string LapTimeLiteral = @"mm\:ss\.fff";

    #endregion // Constants

    #region Test methods

    /// <summary>
    /// A lap completed through the normal lap data path must not be inserted a second time
    /// when a following session history packet reports the same lap again
    /// </summary>
    [TestMethod]
    public void SessionHistoryProcessorCompletedLapIsNotDuplicated()
    {
        var (sessionDbId, participantDbId) = CreateTestEntities(419001, 419, 419002, TestSessionUniqueId, TestCarIndex, 191);

        var sessionRuntimeData = new SessionRuntimeData(2025, TestSessionUniqueId, SessionType.Race)
                                 {
                                     HasParticipants = true,
                                     IsRecordable = true,
                                     CurrentSession = new LiveSessionData
                                                      {
                                                          DbId = sessionDbId,
                                                          SessionGameId = TestSessionUniqueId,
                                                          SessionType = SessionType.Race
                                                      }
                                 };

        var participantRuntimeData = new ParticipantRuntimeData(sessionRuntimeData)
                                     {
                                         IsValidObject = true,
                                         ParticipantDbId = participantDbId,
                                         ArrayIndex = TestCarIndex
                                     };

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(TestCarIndex, participantRuntimeData), "Participant runtime data could not be registered!");

        var packetHeader = new PacketHeader
                           {
                               GameVersion = 2025,
                               PacketType = PacketTypes.SessionHistory,
                               UniqueSessionId = TestSessionUniqueId,
                               PlayerCarIndex = TestCarIndex
                           };

        // The processor is created once per session (before any lap is completed), like in the packet processing flow
        var sessionHistoryProcessor = new SessionHistoryProcessor(TestData.ServiceProvider,
                                                                  packetHeader,
                                                                  new LiveGameData
                                                                  {
                                                                      GameVersion = 2025
                                                                  });

        var lapEntity = new LapEntity
                        {
                            LapNumber = 1,
                            ParticipantId = participantDbId,
                            SessionId = sessionDbId,
                            DriverStatus = DriverStatus.OnTrack,
                            PitStatus = PitStatus.None,
                            ResultStatus = ResultStatus.Active
                        };

        Assert.IsTrue(participantRuntimeData.AddLap(lapEntity), "Lap could not be added to the participant runtime data!");

        lapEntity.LapTime = 90000;
        lapEntity.Sector1Time = 30000;
        lapEntity.Sector2Time = 30000;
        lapEntity.Sector3Time = 30000;
        lapEntity.IsCompleted = true;
        lapEntity.IsFinished = true;

        Assert.IsTrue(participantRuntimeData.CompleteLap(lapEntity.LapNumber), "Lap could not be completed!");

        AssertSingleLapRow(participantDbId, "The completed lap must exist exactly once before the session history packet is processed!");

        var sessionHistory = new SessionHistoryData2025
                             {
                                 CarIndex = TestCarIndex,
                                 NumberOfLaps = 1
                             };

        sessionHistory.LapHistory[0] = new SessionHistoryLapData2025
                                       {
                                           LapTime = 90000,
                                           Sector1Time = 30000,
                                           Sector2Time = 30000,
                                           Sector3Time = 30000,
                                           LapValidFlag = 0x0F
                                       };

        var sessionHistoryData = new SessionHistoryData(packetHeader, sessionHistory);

        var isProcessed = sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Session history packet not correctly processed!");

        AssertSingleLapRow(participantDbId, "The completed lap was inserted a second time by the session history processor!");

        // A repeated history packet for the same lap must not create another row either
        isProcessed = sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Repeated session history packet not correctly processed!");

        AssertSingleLapRow(participantDbId, "The completed lap was duplicated by a repeated session history packet!");
    }

    /// <summary>
    /// An unfinished lap with complete times is completed and an inconsistent lap is invalidated after the final classification
    /// </summary>
    [TestMethod]
    public void SessionHistoryProcessorUnfinishedLapsAreCompletedAndInvalidated()
    {
        var (sessionDbId, participantDbId) = CreateTestEntities(419003, 4191, 419004, TestSessionUniqueId2, TestCarIndex2, 192);

        var sessionRuntimeData = new SessionRuntimeData(2025, TestSessionUniqueId2, SessionType.Race)
                                 {
                                     HasParticipants = true,
                                     IsRecordable = true,
                                     FinalClassificationReceived = true,
                                     CurrentSession = new LiveSessionData
                                                      {
                                                          DbId = sessionDbId,
                                                          SessionGameId = TestSessionUniqueId2,
                                                          SessionType = SessionType.Race
                                                      }
                                 };

        var participantRuntimeData = new ParticipantRuntimeData(sessionRuntimeData)
                                     {
                                         IsValidObject = true,
                                         ParticipantDbId = participantDbId,
                                         ArrayIndex = TestCarIndex2
                                     };

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(TestCarIndex2, participantRuntimeData), "Participant runtime data could not be registered!");

        var packetHeader = new PacketHeader
                           {
                               GameVersion = 2025,
                               PacketType = PacketTypes.SessionHistory,
                               UniqueSessionId = TestSessionUniqueId2,
                               PlayerCarIndex = TestCarIndex2
                           };

        var sessionHistoryProcessor = new SessionHistoryProcessor(TestData.ServiceProvider,
                                                                  packetHeader,
                                                                  new LiveGameData
                                                                  {
                                                                      GameVersion = 2025
                                                                  });

        var lapOne = new LapEntity
                     {
                         LapNumber = 1,
                         ParticipantId = participantDbId,
                         SessionId = sessionDbId
                     };

        Assert.IsTrue(participantRuntimeData.AddLap(lapOne), "The first lap could not be added to the participant runtime data!");

        var lapTwo = new LapEntity
                     {
                         LapNumber = 2,
                         ParticipantId = participantDbId,
                         SessionId = sessionDbId
                     };

        Assert.IsTrue(participantRuntimeData.AddLap(lapTwo), "The second lap could not be added to the participant runtime data!");

        var sessionHistory = new SessionHistoryData2025
                             {
                                 CarIndex = TestCarIndex2,
                                 NumberOfLaps = 2
                             };

        sessionHistory.LapHistory[0] = new SessionHistoryLapData2025
                                       {
                                           LapTime = 90000,
                                           Sector1Time = 30000,
                                           Sector2Time = 30000,
                                           Sector3Time = 30000,
                                           LapValidFlag = 0x0F
                                       };

        sessionHistory.LapHistory[1] = new SessionHistoryLapData2025
                                       {
                                           LapTime = 90000,
                                           Sector1Time = 40000,
                                           Sector2Time = 40000,
                                           Sector3Time = 40000,
                                           LapValidFlag = 0x0F
                                       };

        var sessionHistoryData = new SessionHistoryData(packetHeader, sessionHistory);

        var isProcessed = sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData);

        Assert.IsTrue(isProcessed, "Session history packet not correctly processed!");
        Assert.IsNull(participantRuntimeData.GetLap(1), "The lap with consistent times should be removed from the unfinished laps!");
        Assert.IsNotNull(participantRuntimeData.GetLap(2), "The lap with inconsistent times should stay in the unfinished laps!");
        Assert.IsTrue(lapTwo.IsInvalid, "The lap with inconsistent times should be marked as invalid after the final classification!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var completedLaps = dbFactory.GetRepository<LapRepository>()
                                         ?.GetQuery()
                                         ?.Count(l => l.ParticipantId == participantDbId && l.DbIsCompleted == 1) ?? -1;

            Assert.AreEqual(1, completedLaps, "Exactly the lap with consistent times should be completed in the database!");
        }
    }

    /// <summary>
    /// A changed lap value in a session history packet triggers exactly one database update:
    /// the cached lap converges to the packet values, so a repeated packet performs no further write
    /// </summary>
    [TestMethod]
    public void SessionHistoryProcessorChangedLapValuesAreUpdatedExactlyOnce()
    {
        var (sessionDbId, participantDbId) = CreateTestEntities(419005, 4192, 419006, TestSessionUniqueId3, TestCarIndex3, 193);

        var sessionRuntimeData = new SessionRuntimeData(2025, TestSessionUniqueId3, SessionType.Race)
                                 {
                                     HasParticipants = true,
                                     IsRecordable = true,
                                     CurrentSession = new LiveSessionData
                                                      {
                                                          DbId = sessionDbId,
                                                          SessionGameId = TestSessionUniqueId3,
                                                          SessionType = SessionType.Race
                                                      }
                                 };

        var participantRuntimeData = new ParticipantRuntimeData(sessionRuntimeData)
                                     {
                                         IsValidObject = true,
                                         ParticipantDbId = participantDbId,
                                         ArrayIndex = TestCarIndex3
                                     };

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(TestCarIndex3, participantRuntimeData), "Participant runtime data could not be registered!");

        var packetHeader = new PacketHeader
                           {
                               GameVersion = 2025,
                               PacketType = PacketTypes.SessionHistory,
                               UniqueSessionId = TestSessionUniqueId3,
                               PlayerCarIndex = TestCarIndex3
                           };

        var sessionHistoryProcessor = new SessionHistoryProcessor(TestData.ServiceProvider,
                                                                  packetHeader,
                                                                  new LiveGameData
                                                                  {
                                                                      GameVersion = 2025
                                                                  });

        var lapEntity = new LapEntity
                        {
                            LapNumber = 1,
                            ParticipantId = participantDbId,
                            SessionId = sessionDbId,
                            DriverStatus = DriverStatus.OnTrack,
                            PitStatus = PitStatus.None,
                            ResultStatus = ResultStatus.Active
                        };

        Assert.IsTrue(participantRuntimeData.AddLap(lapEntity), "Lap could not be added to the participant runtime data!");

        lapEntity.LapTime = 90000;
        lapEntity.Sector1Time = 30000;
        lapEntity.Sector2Time = 30000;
        lapEntity.Sector3Time = 30000;
        lapEntity.IsCompleted = true;
        lapEntity.IsFinished = true;

        Assert.IsTrue(participantRuntimeData.CompleteLap(lapEntity.LapNumber), "Lap could not be completed!");

        // The history packet reports changed times for the completed lap
        var sessionHistory = new SessionHistoryData2025
                             {
                                 CarIndex = TestCarIndex3,
                                 NumberOfLaps = 1
                             };

        sessionHistory.LapHistory[0] = new SessionHistoryLapData2025
                                       {
                                           LapTime = 91000,
                                           Sector1Time = 31000,
                                           Sector2Time = 30000,
                                           Sector3Time = 30000,
                                           LapValidFlag = 0x0F
                                       };

        var sessionHistoryData = new SessionHistoryData(packetHeader, sessionHistory);

        Assert.IsTrue(sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData), "Session history packet not correctly processed!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapRow = dbFactory.GetRepository<LapRepository>()
                                  ?.GetQuery()
                                  ?.FirstOrDefault(l => l.ParticipantId == participantDbId && l.LapNumber == 1);

            Assert.IsNotNull(lapRow, "The lap row must exist after the first session history packet!");
            Assert.AreEqual(91000u, lapRow.LapTime, "The changed lap time was not written to the database!");
            Assert.AreEqual(31000u, lapRow.Sector1Time, "The changed sector 1 time was not written to the database!");
        }

        var cachedLap = LapRepositoryCache.GetByLapNumberParticipant(1, participantDbId);

        Assert.IsNotNull(cachedLap, "The lap must be cached after the first session history packet!");
        Assert.AreEqual(91000u, cachedLap.LapTime, "The cached lap time must converge to the packet value after the update!");
        Assert.AreEqual(31000u, cachedLap.Sector1Time, "The cached sector 1 time must converge to the packet value after the update!");
        Assert.AreEqual(30000u, cachedLap.Sector2Time, "The cached sector 2 time must converge to the packet value after the update!");
        Assert.AreEqual(30000u, cachedLap.Sector3Time, "The cached sector 3 time must converge to the packet value after the update!");

        // A sentinel value written directly to the database reveals whether the repeated packet updates the row again
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(dbFactory.GetRepository<LapRepository>()?.Refresh(l => l.ParticipantId == participantDbId && l.LapNumber == 1,
                                                                            obj => obj.Sector3Time = SentinelSector3Time),
                          "The sentinel value could not be written to the lap row!");
        }

        Assert.IsTrue(sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData), "Repeated session history packet not correctly processed!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapRow = dbFactory.GetRepository<LapRepository>()
                                  ?.GetQuery()
                                  ?.FirstOrDefault(l => l.ParticipantId == participantDbId && l.LapNumber == 1);

            Assert.IsNotNull(lapRow, "The lap row must still exist after the repeated session history packet!");
            Assert.AreEqual(SentinelSector3Time, lapRow.Sector3Time, "The repeated session history packet must not update the unchanged lap again!");
        }
    }

    /// <summary>
    /// The fastest lap ranking updates the fastest lap of the driver, but must not replace the time table in a race
    /// </summary>
    [TestMethod]
    public void SessionHistoryProcessorRaceFastestLapKeepsTimeTableUntouched()
    {
        var (sessionDbId, participantDbId) = CreateTestEntities(419011, 4195, 419012, TestSessionUniqueId6, TestCarIndex6, 196);

        var (sessionRuntimeData, sessionHistoryProcessor, packetHeader) = CreateProcessor(sessionDbId, participantDbId, TestSessionUniqueId6, TestCarIndex6);

        var liveDriverData = new LiveDriverData
                             {
                                 ArrayIndex = TestCarIndex6
                             };

        sessionRuntimeData.CurrentSession.Drivers.Add(liveDriverData);
        sessionRuntimeData.Participants[TestCarIndex6].LiveData = liveDriverData;

        var sessionHistoryData = CreateSessionHistoryData(packetHeader, TestCarIndex6, HistoryLapTime);

        Assert.IsTrue(sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData), "Session history packet not correctly processed!");
        Assert.AreEqual((long)HistoryLapTime, (long)liveDriverData.FastestLapTime, "The fastest lap time of the driver should be updated!");
        Assert.IsEmpty(sessionRuntimeData.CurrentSession.TimeTable, "The fastest lap ranking must not replace the time table in a race!");
    }

    /// <summary>
    /// A lap inserted by a session history packet invalidates the cached fastest lap of the session, so the new lap is
    /// reported instead of the state of the last calculation
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    public async Task SessionHistoryProcessorInsertedLapInvalidatesFastestLapCache()
    {
        var (sessionDbId, participantDbId) = CreateTestEntities(419007, 4193, 419008, TestSessionUniqueId4, TestCarIndex4, 194);

        var emptyLapData = await FastestLapPerSessionCache.GetFastestLapDataForSessionAsync(sessionDbId).ConfigureAwait(false);

        Assert.IsNull(emptyLapData.FastestLap, "A session without laps must not report a fastest lap!");

        var (sessionRuntimeData, sessionHistoryProcessor, packetHeader) = CreateProcessor(sessionDbId, participantDbId, TestSessionUniqueId4, TestCarIndex4);

        var sessionHistoryData = CreateSessionHistoryData(packetHeader, TestCarIndex4, HistoryLapTime);

        Assert.IsTrue(sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData), "Session history packet not correctly processed!");

        var insertedLapData = await FastestLapPerSessionCache.GetFastestLapDataForSessionAsync(sessionDbId).ConfigureAwait(false);

        Assert.AreEqual(TimeSpan.FromMilliseconds(HistoryLapTime).ToString(LapTimeLiteral, CultureInfo.InvariantCulture), insertedLapData.FastestLap, "The lap inserted by the session history packet should be reported as fastest lap!");
    }

    /// <summary>
    /// A stored lap refreshed by a session history packet invalidates the cached fastest lap of the session, so the
    /// new lap time is reported instead of the state of the last calculation
    /// </summary>
    /// <returns>A task that represents the asynchronous operation</returns>
    [TestMethod]
    public async Task SessionHistoryProcessorRefreshedLapInvalidatesFastestLapCache()
    {
        var (sessionDbId, participantDbId) = CreateTestEntities(419009, 4194, 419010, TestSessionUniqueId5, TestCarIndex5, 195);

        // The lap is stored without being cached, so the session history packet refreshes the stored row
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapEntity = new LapEntity
                            {
                                LapNumber = 1,
                                ParticipantId = participantDbId,
                                SessionId = sessionDbId,
                                LapTime = StoredLapTime,
                                Sector1Time = 32000,
                                Sector2Time = 30000,
                                Sector3Time = 30000,
                                IsCompleted = true,
                                DriverStatus = DriverStatus.OnTrack,
                                PitStatus = PitStatus.None,
                                ResultStatus = ResultStatus.Active
                            };

            Assert.IsTrue(await (dbFactory.GetRepository<LapRepository>()?.AddAsync(lapEntity) ?? Task.FromResult(false)).ConfigureAwait(false), "Lap entity could not be added to the database!");
        }

        var storedLapData = await FastestLapPerSessionCache.GetFastestLapDataForSessionAsync(sessionDbId).ConfigureAwait(false);

        Assert.AreEqual(TimeSpan.FromMilliseconds(StoredLapTime).ToString(LapTimeLiteral, CultureInfo.InvariantCulture), storedLapData.FastestLap, "The already stored lap should be reported as fastest lap!");

        var (sessionRuntimeData, sessionHistoryProcessor, packetHeader) = CreateProcessor(sessionDbId, participantDbId, TestSessionUniqueId5, TestCarIndex5);

        var sessionHistoryData = CreateSessionHistoryData(packetHeader, TestCarIndex5, HistoryLapTime);

        Assert.IsTrue(sessionHistoryProcessor.Process(sessionHistoryData, sessionRuntimeData), "Session history packet not correctly processed!");

        var refreshedLapData = await FastestLapPerSessionCache.GetFastestLapDataForSessionAsync(sessionDbId).ConfigureAwait(false);

        Assert.AreEqual(TimeSpan.FromMilliseconds(HistoryLapTime).ToString(LapTimeLiteral, CultureInfo.InvariantCulture), refreshedLapData.FastestLap, "The lap time refreshed by the session history packet should be reported as fastest lap!");
    }

    /// <summary>
    /// An unknown lap with minute parts in its sector times is inserted with the combined sector times, and a repeated
    /// packet does not update the stored row again
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void SessionHistoryProcessorUnknownLapWithSectorMinutesIsStoredCombined(int gameVersion)
    {
        var fixture = CreateMinutesFixture(0, gameVersion);
        var sessionHistoryData = CreateMinutesHistoryData(fixture.PacketHeader, [CreateMinutesLap(gameVersion, MinutesLapTime, [5100, 1, 2000, 1, 2000, 1])]);

        Assert.IsTrue(fixture.Processor.Process(sessionHistoryData, fixture.SessionRuntimeData), $"F1 {gameVersion} session history packet not correctly processed!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapRow = GetLapRow(dbFactory, fixture.ParticipantDbId, 1);

            Assert.IsNotNull(lapRow, $"The unknown lap of F1 {gameVersion} must be inserted!");
            Assert.AreEqual(MinutesLapTime, lapRow.LapTime, $"The lap time of F1 {gameVersion} must be stored!");
            Assert.AreEqual(MinutesSector1, lapRow.Sector1Time, $"The sector 1 time of F1 {gameVersion} must include the minute part!");
            Assert.AreEqual(MinutesSector2, lapRow.Sector2Time, $"The sector 2 time of F1 {gameVersion} must include the minute part!");
            Assert.AreEqual(MinutesSector3, lapRow.Sector3Time, $"The sector 3 time of F1 {gameVersion} must include the minute part!");
        }

        AssertMinutesFastestSectors(fixture, gameVersion);

        // A sentinel written directly to the database reveals whether the repeated packet updates the row again
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(dbFactory.GetRepository<LapRepository>()?.Refresh(l => l.ParticipantId == fixture.ParticipantDbId && l.LapNumber == 1,
                                                                            obj => obj.Sector3Time = SentinelSector3Time),
                          "The sentinel value could not be written to the lap row!");
        }

        Assert.IsTrue(fixture.Processor.Process(sessionHistoryData, fixture.SessionRuntimeData), $"Repeated F1 {gameVersion} session history packet not correctly processed!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.AreEqual(SentinelSector3Time, GetLapRow(dbFactory, fixture.ParticipantDbId, 1)?.Sector3Time, $"The repeated packet of F1 {gameVersion} must not update the unchanged lap again!");
        }
    }

    /// <summary>
    /// A stored lap that holds the millisecond parts only is corrected by a session history packet with minute parts
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [TestCategory("AC5")]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void SessionHistoryProcessorStoredLapIsCorrectedWithSectorMinutes(int gameVersion)
    {
        var fixture = CreateMinutesFixture(1, gameVersion);

        // The lap is stored with the millisecond parts only and is not cached
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapEntity = new LapEntity
                            {
                                LapNumber = 1,
                                ParticipantId = fixture.ParticipantDbId,
                                SessionId = fixture.SessionDbId,
                                LapTime = MinutesLapTime,
                                Sector1Time = 5100,
                                Sector2Time = 2000,
                                Sector3Time = 2000,
                                IsCompleted = true,
                                DriverStatus = DriverStatus.OnTrack,
                                PitStatus = PitStatus.None,
                                ResultStatus = ResultStatus.Active
                            };

            Assert.IsTrue(dbFactory.GetRepository<LapRepository>()?.Add(lapEntity), "Lap entity could not be added to the database!");
        }

        var sessionHistoryData = CreateMinutesHistoryData(fixture.PacketHeader, [CreateMinutesLap(gameVersion, MinutesLapTime, [5100, 1, 2000, 1, 2000, 1])]);

        Assert.IsTrue(fixture.Processor.Process(sessionHistoryData, fixture.SessionRuntimeData), $"F1 {gameVersion} session history packet not correctly processed!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapRow = GetLapRow(dbFactory, fixture.ParticipantDbId, 1);

            Assert.IsNotNull(lapRow, $"The stored lap of F1 {gameVersion} must still exist!");
            Assert.AreEqual(MinutesSector1, lapRow.Sector1Time, $"The sector 1 time of F1 {gameVersion} must be corrected with the minute part!");
            Assert.AreEqual(MinutesSector2, lapRow.Sector2Time, $"The sector 2 time of F1 {gameVersion} must include the minute part!");
            Assert.AreEqual(MinutesSector3, lapRow.Sector3Time, $"The sector 3 time of F1 {gameVersion} must be corrected with the minute part!");
        }

        AssertMinutesFastestSectors(fixture, gameVersion);
    }

    /// <summary>
    /// A lap the participant runtime data still holds gets the combined sector times, and a later faster sector 1
    /// without a minute part is the fastest sector 1
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [TestCategory("AC6")]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void SessionHistoryProcessorRuntimeLapGetsSectorMinutes(int gameVersion)
    {
        var fixture = CreateMinutesFixture(2, gameVersion);
        var participantRuntimeData = fixture.SessionRuntimeData.Participants[MinutesCarIndex];
        var lapOne = new LapEntity
                     {
                         LapNumber = 1,
                         ParticipantId = fixture.ParticipantDbId,
                         SessionId = fixture.SessionDbId
                     };

        Assert.IsTrue(participantRuntimeData.AddLap(lapOne), "The first lap could not be added to the participant runtime data!");
        Assert.IsTrue(participantRuntimeData.AddLap(new LapEntity
                                                    {
                                                        LapNumber = 2,
                                                        ParticipantId = fixture.ParticipantDbId,
                                                        SessionId = fixture.SessionDbId
                                                    }),
                      "The second lap could not be added to the participant runtime data!");

        var sessionHistoryData = CreateMinutesHistoryData(fixture.PacketHeader,
                                                          [
                                                              CreateMinutesLap(gameVersion, MinutesLapTime, [5100, 1, 2000, 1, 2000, 1]),
                                                              CreateMinutesLap(gameVersion, 90000, [30000, 0, 30000, 0, 30000, 0])
                                                          ]);

        Assert.IsTrue(fixture.Processor.Process(sessionHistoryData, fixture.SessionRuntimeData), $"F1 {gameVersion} session history packet not correctly processed!");
        Assert.AreEqual(MinutesLapTime, lapOne.LapTime, $"The lap time of F1 {gameVersion} must be taken from the packet!");
        Assert.AreEqual(MinutesSector1, lapOne.Sector1Time, $"The sector 1 time of the runtime lap of F1 {gameVersion} must include the minute part!");
        Assert.AreEqual(MinutesSector2, lapOne.Sector2Time, $"The sector 2 time of the runtime lap of F1 {gameVersion} must include the minute part!");
        Assert.AreEqual(MinutesSector3, lapOne.Sector3Time, $"The sector 3 time of the runtime lap of F1 {gameVersion} must include the minute part!");
        Assert.AreEqual(30000u, fixture.LiveDriverData.FastestSector1, $"The faster sector 1 of F1 {gameVersion} must be the fastest one of the driver!");
        Assert.AreEqual(30000u, fixture.SessionRuntimeData.CurrentSession.FastestSector1, $"The faster sector 1 of F1 {gameVersion} must be the fastest one of the session!");
    }

    /// <summary>
    /// A participant entry without data makes the processing fail and records the exception type
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void SessionHistoryProcessorMissingParticipantDataRecordsExceptionType()
    {
        var sessionRuntimeData = new SessionRuntimeData(2025, TestSessionUniqueId, SessionType.Race)
                                 {
                                     HasParticipants = true,
                                     CurrentSession = new LiveSessionData
                                                      {
                                                          SessionGameId = TestSessionUniqueId,
                                                          SessionType = SessionType.Race
                                                      }
                                 };

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(TestCarIndex, null!), "The participant entry could not be registered!");

        var packetHeader = new PacketHeader
                           {
                               GameVersion = 2025,
                               PacketType = PacketTypes.SessionHistory,
                               UniqueSessionId = TestSessionUniqueId,
                               PlayerCarIndex = TestCarIndex
                           };

        var sessionHistoryProcessor = new SessionHistoryProcessor(TestData.ServiceProvider,
                                                                  packetHeader,
                                                                  new LiveGameData
                                                                  {
                                                                      GameVersion = 2025
                                                                  });

        var isProcessed = sessionHistoryProcessor.Process(CreateSessionHistoryData(packetHeader, TestCarIndex, 90000), sessionRuntimeData);

        Assert.IsFalse(isProcessed, "A failing session history processing must not be reported as processed!");
        Assert.AreEqual("NullReferenceException", sessionHistoryProcessor.LastExceptionType, "The exception type of the failure must be recorded!");
        Assert.IsNotEmpty(sessionHistoryProcessor.LastException, "The exception text of the failure must be recorded!");
    }

    #endregion // Test methods

    #region Methods

    /// <summary>
    /// Creates the driver, nationality, team, session and participant entities used by a test
    /// </summary>
    /// <param name="driverGameId">Game id of the driver</param>
    /// <param name="nationalityGameId">Game id of the nationality</param>
    /// <param name="teamGameId">Game id of the team</param>
    /// <param name="sessionUniqueId">Unique game session id</param>
    /// <param name="carIndex">Car index of the participant in the game packet arrays</param>
    /// <param name="trackNumber">Game id of the track of the session</param>
    /// <returns>Tuple with the database ids of the created session and participant</returns>
    private static (long SessionDbId, long ParticipantDbId) CreateTestEntities(int driverGameId, ushort nationalityGameId, int teamGameId, ulong sessionUniqueId, ushort carIndex, int trackNumber)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var driverEntity = new DriverEntity
                               {
                                   DriverGameId = driverGameId,
                                   Name = "Test Driver"
                               };

            Assert.IsTrue(dbFactory.GetRepository<DriverRepository>()?.Add(driverEntity), "Driver entity could not be added to the database!");

            var nationalityEntity = new NationalityEntity
                                    {
                                        NationalityGameId = nationalityGameId,
                                        Name = "Test Nationality"
                                    };

            Assert.IsTrue(dbFactory.GetRepository<NationalityRepository>()?.Add(nationalityEntity), "Nationality entity could not be added to the database!");

            var teamEntity = new TeamEntity
                             {
                                 TeamGameId = teamGameId,
                                 Name = "Test Team"
                             };

            Assert.IsTrue(dbFactory.GetRepository<TeamRepository>()?.Add(teamEntity), "Team entity could not be added to the database!");

            // The session query includes the track, so the session needs a track that exists in the test database
            var trackEntity = new TrackEntity
                              {
                                  TrackNumber = trackNumber,
                                  Name = "Test Track",
                                  LapReferenceTime = ReferenceLapTime,
                                  Sector1ReferenceTime = 30000,
                                  Sector2ReferenceTime = 30000,
                                  Sector3ReferenceTime = 30000
                              };

            Assert.IsTrue(dbFactory.GetRepository<TrackRepository>()?.Add(trackEntity), "Track entity could not be added to the database!");

            var sessionEntity = new SessionEntity
                                {
                                    SessionId = sessionUniqueId,
                                    CreationTimestamp = DateTime.UtcNow,
                                    SessionType = SessionType.Race,
                                    TrackId = trackEntity.Id,
                                    GameVersionId = 1
                                };

            Assert.IsTrue(dbFactory.GetRepository<SessionRepository>()?.Add(sessionEntity), "Session entity could not be added to the database!");

            var participantEntity = new ParticipantEntity
                                    {
                                        SessionId = sessionEntity.Id,
                                        DriverId = driverEntity.Id,
                                        NationalityId = nationalityEntity.Id,
                                        TeamId = teamEntity.Id,
                                        DriverName = "Test Driver",
                                        ArrayIndex = carIndex
                                    };

            Assert.IsTrue(dbFactory.GetRepository<ParticipantRepository>()?.Add(participantEntity), "Participant entity could not be added to the database!");

            return (sessionEntity.Id, participantEntity.Id);
        }
    }

    /// <summary>
    /// Creates the session runtime data, the participant runtime data and the session history processor of a test
    /// </summary>
    /// <param name="sessionDbId">Database id of the session</param>
    /// <param name="participantDbId">Database id of the participant</param>
    /// <param name="sessionUniqueId">Unique game session id</param>
    /// <param name="carIndex">Car index of the participant in the game packet arrays</param>
    /// <returns>Tuple with the created session runtime data, the processor and the packet header</returns>
    private static (SessionRuntimeData SessionRuntimeData, SessionHistoryProcessor Processor, PacketHeader PacketHeader) CreateProcessor(long sessionDbId, long participantDbId, ulong sessionUniqueId, ushort carIndex)
    {
        var sessionRuntimeData = new SessionRuntimeData(2025, sessionUniqueId, SessionType.Race)
                                 {
                                     HasParticipants = true,
                                     IsRecordable = true,
                                     CurrentSession = new LiveSessionData
                                                      {
                                                          DbId = sessionDbId,
                                                          SessionGameId = sessionUniqueId,
                                                          SessionType = SessionType.Race
                                                      }
                                 };

        var participantRuntimeData = new ParticipantRuntimeData(sessionRuntimeData)
                                     {
                                         IsValidObject = true,
                                         ParticipantDbId = participantDbId,
                                         ArrayIndex = carIndex
                                     };

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(carIndex, participantRuntimeData), "Participant runtime data could not be registered!");

        var packetHeader = new PacketHeader
                           {
                               GameVersion = 2025,
                               PacketType = PacketTypes.SessionHistory,
                               UniqueSessionId = sessionUniqueId,
                               PlayerCarIndex = carIndex
                           };

        var sessionHistoryProcessor = new SessionHistoryProcessor(TestData.ServiceProvider,
                                                                  packetHeader,
                                                                  new LiveGameData
                                                                  {
                                                                      GameVersion = 2025
                                                                  });

        return (sessionRuntimeData, sessionHistoryProcessor, packetHeader);
    }

    /// <summary>
    /// Creates a session history packet reporting a single completed lap
    /// </summary>
    /// <param name="packetHeader">Header of the packet</param>
    /// <param name="carIndex">Car index of the participant in the game packet arrays</param>
    /// <param name="lapTime">Lap time in milliseconds of the reported lap</param>
    /// <returns>Session history packet data</returns>
    private static SessionHistoryData CreateSessionHistoryData(PacketHeader packetHeader, ushort carIndex, uint lapTime)
    {
        var sessionHistory = new SessionHistoryData2025
                             {
                                 CarIndex = carIndex,
                                 NumberOfLaps = 1
                             };

        sessionHistory.LapHistory[0] = new SessionHistoryLapData2025
                                       {
                                           LapTime = lapTime,
                                           Sector1Time = (ushort)(lapTime / 3U),
                                           Sector2Time = (ushort)(lapTime / 3U),
                                           Sector3Time = (ushort)(lapTime - (2U * (lapTime / 3U))),
                                           LapValidFlag = 0x0F
                                       };

        return new SessionHistoryData(packetHeader, sessionHistory);
    }

    /// <summary>
    /// Asserts that exactly one lap row exists for the test participant and lap number 1
    /// </summary>
    /// <param name="participantDbId">Database id of the test participant</param>
    /// <param name="message">Assert message shown when the row count is wrong</param>
    private static void AssertSingleLapRow(long participantDbId, string message)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapRows = dbFactory.GetRepository<LapRepository>()
                                   ?.GetQuery()
                                   ?.Where(l => l.ParticipantId == participantDbId && l.LapNumber == 1)
                                   .ToList();

            Assert.IsNotNull(lapRows, "Lap query returned no result!");
            Assert.HasCount(1, lapRows, message);
        }
    }

    /// <summary>
    /// Creates the entities, the runtime data and the processor of a minute part test; the entities are unique per
    /// test and game version
    /// </summary>
    /// <param name="testIndex">Index of the test (0 to 2)</param>
    /// <param name="gameVersion">Game version (2023 to 2026)</param>
    /// <returns>The fixture of the test</returns>
    private static (SessionRuntimeData SessionRuntimeData, SessionHistoryProcessor Processor, PacketHeader PacketHeader, LiveDriverData LiveDriverData, long SessionDbId, long ParticipantDbId) CreateMinutesFixture(int testIndex, int gameVersion)
    {
        var key = (testIndex * 10) + (gameVersion - 2023);
        var sessionUniqueId = 704704000000UL + (ulong)key;
        var (sessionDbId, participantDbId) = CreateTestEntities(704000 + key, (ushort)(1700 + key), 704100 + key, sessionUniqueId, MinutesCarIndex, 704200 + key);

        var sessionRuntimeData = new SessionRuntimeData(gameVersion, sessionUniqueId, SessionType.Race)
                                 {
                                     HasParticipants = true,
                                     IsRecordable = true,
                                     CurrentSession = new LiveSessionData
                                                      {
                                                          DbId = sessionDbId,
                                                          SessionGameId = sessionUniqueId,
                                                          SessionType = SessionType.Race
                                                      }
                                 };

        var liveDriverData = new LiveDriverData
                             {
                                 ArrayIndex = MinutesCarIndex
                             };

        var participantRuntimeData = new ParticipantRuntimeData(sessionRuntimeData)
                                     {
                                         IsValidObject = true,
                                         ParticipantDbId = participantDbId,
                                         ArrayIndex = MinutesCarIndex,
                                         LiveData = liveDriverData
                                     };

        sessionRuntimeData.CurrentSession.Drivers.Add(liveDriverData);

        Assert.IsTrue(sessionRuntimeData.Participants.TryAdd(MinutesCarIndex, participantRuntimeData), "Participant runtime data could not be registered!");

        var packetHeader = new PacketHeader
                           {
                               GameVersion = (ushort)gameVersion,
                               PacketType = PacketTypes.SessionHistory,
                               UniqueSessionId = sessionUniqueId,
                               PlayerCarIndex = MinutesCarIndex
                           };

        var processor = new SessionHistoryProcessor(TestData.ServiceProvider,
                                                    packetHeader,
                                                    new LiveGameData
                                                    {
                                                        GameVersion = gameVersion
                                                    });

        return (sessionRuntimeData, processor, packetHeader, liveDriverData, sessionDbId, participantDbId);
    }

    /// <summary>
    /// Creates a lap history entry of the game version of the header with all valid flags set
    /// </summary>
    /// <param name="gameVersion">Game version (2023 to 2026)</param>
    /// <param name="lapTime">Lap time in milliseconds</param>
    /// <param name="sectorParts">Millisecond part and minute part of sector 1, 2 and 3 in this order</param>
    /// <returns>Lap history entry</returns>
    private static SessionHistoryLapData2023 CreateMinutesLap(int gameVersion, uint lapTime, ushort[] sectorParts)
    {
        var lap = gameVersion switch
                  {
                      2023 => new SessionHistoryLapData2023(),
                      2024 => new SessionHistoryLapData2024(),
                      2026 => new SessionHistoryLapData2026(),
                      _ => new SessionHistoryLapData2025()
                  };

        lap.LapTime = lapTime;
        lap.Sector1Time = sectorParts[0];
        lap.Sector1TimeMinutes = sectorParts[1];
        lap.Sector2Time = sectorParts[2];
        lap.Sector2TimeMinutes = sectorParts[3];
        lap.Sector3Time = sectorParts[4];
        lap.Sector3TimeMinutes = sectorParts[5];
        lap.LapValidFlag = 0x0F;

        return lap;
    }

    /// <summary>
    /// Creates a session history packet of the game version of the header reporting the given laps
    /// </summary>
    /// <param name="packetHeader">Header of the packet</param>
    /// <param name="laps">Laps created for the game version of the header</param>
    /// <returns>Session history packet data</returns>
    private static SessionHistoryData CreateMinutesHistoryData(PacketHeader packetHeader, SessionHistoryLapData2023[] laps)
    {
        ISessionHistoryDataBase sessionHistory = packetHeader.GameVersion switch
                                                 {
                                                     2023 => new SessionHistoryData2023(),
                                                     2024 => new SessionHistoryData2024(),
                                                     2026 => new SessionHistoryData2026(),
                                                     _ => new SessionHistoryData2025()
                                                 };

        sessionHistory.CarIndex = MinutesCarIndex;
        sessionHistory.NumberOfLaps = (ushort)laps.Length;

        for (var lap = 0; lap < laps.Length; ++lap)
        {
            sessionHistory.LapHistory[lap] = laps[lap];
        }

        return new SessionHistoryData(packetHeader, sessionHistory);
    }

    /// <summary>
    /// Reads the stored lap row of a participant
    /// </summary>
    /// <param name="dbFactory">Repository factory</param>
    /// <param name="participantDbId">Database id of the participant</param>
    /// <param name="lapNumber">Number of the lap</param>
    /// <returns>Lap row or null</returns>
    private static LapEntity? GetLapRow(RepositoryFactory dbFactory, long participantDbId, int lapNumber)
    {
        return dbFactory.GetRepository<LapRepository>()
                        ?.GetQuery()
                        ?.FirstOrDefault(l => l.ParticipantId == participantDbId && l.LapNumber == lapNumber);
    }

    /// <summary>
    /// Asserts that the combined sector times of the minute part tests are the fastest sectors of the driver and the session
    /// </summary>
    /// <param name="fixture">Fixture of the test</param>
    /// <param name="gameVersion">Game version</param>
    private static void AssertMinutesFastestSectors((SessionRuntimeData SessionRuntimeData, SessionHistoryProcessor Processor, PacketHeader PacketHeader, LiveDriverData LiveDriverData, long SessionDbId, long ParticipantDbId) fixture, int gameVersion)
    {
        var liveSession = fixture.SessionRuntimeData.CurrentSession;

        Assert.AreEqual(MinutesSector1, fixture.LiveDriverData.FastestSector1, $"The combined sector 1 of F1 {gameVersion} must be the fastest one of the driver!");
        Assert.AreEqual(MinutesSector2, fixture.LiveDriverData.FastestSector2, $"The combined sector 2 of F1 {gameVersion} must be the fastest one of the driver!");
        Assert.AreEqual(MinutesSector3, fixture.LiveDriverData.FastestSector3, $"The combined sector 3 of F1 {gameVersion} must be the fastest one of the driver!");
        Assert.AreEqual(MinutesSector1, liveSession.FastestSector1, $"The combined sector 1 of F1 {gameVersion} must be the fastest one of the session!");
        Assert.AreEqual(MinutesSector2, liveSession.FastestSector2, $"The combined sector 2 of F1 {gameVersion} must be the fastest one of the session!");
        Assert.AreEqual(MinutesSector3, liveSession.FastestSector3, $"The combined sector 3 of F1 {gameVersion} must be the fastest one of the session!");
    }

    #endregion // Methods
}