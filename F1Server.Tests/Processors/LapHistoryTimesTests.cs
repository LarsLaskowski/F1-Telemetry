using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Service.Processors;

namespace F1Server.Tests.Processors;

/// <summary>
/// Class to test the lap history times class
/// </summary>
[TestClass]
public class LapHistoryTimesTests
{
    #region Test methods

    /// <summary>
    /// Lap history data without minute parts keeps its millisecond values
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [TestCategory("AC7")]
    [DataRow(2021)]
    [DataRow(2022)]
    public void LapHistoryTimesWithoutMinutesKeepsMilliseconds(int gameVersion)
    {
        var lapTimes = new LapHistoryTimes(CreateLapWithoutMinutes(gameVersion));

        Assert.AreEqual(37100u, lapTimes.LapTime, $"The lap time of F1 {gameVersion} must be kept!");
        Assert.AreEqual(5100u, lapTimes.Sector1Time, $"The sector 1 time of F1 {gameVersion} must stay the millisecond value!");
        Assert.AreEqual(30000u, lapTimes.Sector2Time, $"The sector 2 time of F1 {gameVersion} must stay the millisecond value!");
        Assert.AreEqual(2000u, lapTimes.Sector3Time, $"The sector 3 time of F1 {gameVersion} must stay the millisecond value!");
        Assert.IsTrue(lapTimes.IsLapTimeCompleteValid, $"The lap of F1 {gameVersion} with all valid flags must be complete and valid!");
    }

    /// <summary>
    /// Lap history data of F1 2023 and later combines the minute and millisecond part of all three sectors
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    [TestMethod]
    [TestCategory("AC7")]
    [DataRow(2023)]
    [DataRow(2024)]
    [DataRow(2025)]
    [DataRow(2026)]
    public void LapHistoryTimesWithMinutesCombinesAllSectors(int gameVersion)
    {
        var lapTimes = new LapHistoryTimes(CreateLapWithMinutes(gameVersion));

        Assert.AreEqual(157100u, lapTimes.LapTime, $"The lap time of F1 {gameVersion} must be kept!");
        Assert.AreEqual(65100u, lapTimes.Sector1Time, $"The sector 1 time of F1 {gameVersion} must include the minute part!");
        Assert.AreEqual(30000u, lapTimes.Sector2Time, $"The sector 2 time of F1 {gameVersion} must stay the millisecond value without a minute part!");
        Assert.AreEqual(62000u, lapTimes.Sector3Time, $"The sector 3 time of F1 {gameVersion} must include the minute part!");
        Assert.IsTrue(lapTimes.IsLapTimeCompleteValid, $"The lap of F1 {gameVersion} with all valid flags must be complete and valid!");
    }

    #endregion // Test methods

    #region Methods

    /// <summary>
    /// Creates a lap history entry without minute parts: 5 100, 30 000 and 2 000 ms, all valid flags set
    /// </summary>
    /// <param name="gameVersion">Game version (2021 or 2022)</param>
    /// <returns>Lap history entry</returns>
    private static ILapHistoryDataBase CreateLapWithoutMinutes(int gameVersion)
    {
        ILapHistoryDataBase lap = gameVersion switch
                                  {
                                      2021 => new SessionHistoryLapData2021
                                              {
                                                  LapTime = 37100,
                                                  Sector1Time = 5100,
                                                  Sector2Time = 30000,
                                                  Sector3Time = 2000,
                                                  LapValidFlag = 0x0F
                                              },
                                      _ => new SessionHistoryLapData2022
                                           {
                                               LapTime = 37100,
                                               Sector1Time = 5100,
                                               Sector2Time = 30000,
                                               Sector3Time = 2000,
                                               LapValidFlag = 0x0F
                                           }
                                  };

        return lap;
    }

    /// <summary>
    /// Creates a lap history entry with the sectors 1 min + 5 100 ms, 0 min + 30 000 ms and 1 min + 2 000 ms, all valid flags set
    /// </summary>
    /// <param name="gameVersion">Game version (2023 to 2026)</param>
    /// <returns>Lap history entry</returns>
    private static SessionHistoryLapData2023 CreateLapWithMinutes(int gameVersion)
    {
        SessionHistoryLapData2023 lap = gameVersion switch
                                        {
                                            2023 => new SessionHistoryLapData2023(),
                                            2024 => new SessionHistoryLapData2024(),
                                            2026 => new SessionHistoryLapData2026(),
                                            _ => new SessionHistoryLapData2025()
                                        };

        lap.LapTime = 157100;
        lap.Sector1Time = 5100;
        lap.Sector1TimeMinutes = 1;
        lap.Sector2Time = 30000;
        lap.Sector3Time = 2000;
        lap.Sector3TimeMinutes = 1;
        lap.LapValidFlag = 0x0F;

        return lap;
    }

    #endregion // Methods
}