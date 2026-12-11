using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Db.Entity;
using F1Server.Service.Tracks;

namespace F1Server.Tests.Data;

/// <summary>
/// Provides motion and lap data of every game version with decoded motion packets (F1 2021 - F1 2026) and stored test
/// shapes for the track shape tests
/// </summary>
internal static class TrackShapeTestData
{
    #region Methods

    /// <summary>
    /// Creates empty motion data of the given game version
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <returns>Motion data</returns>
    public static IMotionBase CreateMotion(int gameVersion)
    {
        IMotionBase motion = gameVersion switch
                             {
                                 2021 => new Motion2021(),
                                 2022 => new Motion2022(),
                                 2023 => new Motion2023(),
                                 2024 => new Motion2024(),
                                 2025 => new Motion2025(),
                                 2026 => new Motion2026(),
                                 _ => throw new ArgumentOutOfRangeException(nameof(gameVersion))
                             };

        motion.CarMotionData[0].WorldPositionX = 100f;
        motion.CarMotionData[0].WorldPositionY = 5f;
        motion.CarMotionData[0].WorldPositionZ = -200f;
        motion.CarMotionData[1].WorldPositionX = 110f;
        motion.CarMotionData[1].WorldPositionY = 5f;
        motion.CarMotionData[1].WorldPositionZ = -190f;

        return motion;
    }

    /// <summary>
    /// Creates the lap data of one car of the given game version
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="lapDistance">Lap distance in meters</param>
    /// <param name="pitStatus">Pit status</param>
    /// <param name="driverStatus">Driver status</param>
    /// <param name="resultStatus">Result status</param>
    /// <returns>Lap data of the car</returns>
    public static ILapDataBase CreateCarLapData(int gameVersion, float lapDistance, PitStatus pitStatus, DriverStatus driverStatus, ResultStatus resultStatus)
    {
        return gameVersion switch
               {
                   2021 => new LapData2021
                           {
                               LapDistance = lapDistance,
                               CurrentPitStatus = pitStatus,
                               CurrentDriverStatus = driverStatus,
                               CurrentResultStatus = resultStatus
                           },
                   2022 => new LapData2022
                           {
                               LapDistance = lapDistance,
                               CurrentPitStatus = pitStatus,
                               CurrentDriverStatus = driverStatus,
                               CurrentResultStatus = resultStatus
                           },
                   2023 => new LapData2023
                           {
                               LapDistance = lapDistance,
                               CurrentPitStatus = pitStatus,
                               CurrentDriverStatus = driverStatus,
                               CurrentResultStatus = resultStatus
                           },
                   2024 => new LapData2024
                           {
                               LapDistance = lapDistance,
                               CurrentPitStatus = pitStatus,
                               CurrentDriverStatus = driverStatus,
                               CurrentResultStatus = resultStatus
                           },
                   2025 => new LapData2025
                           {
                               LapDistance = lapDistance,
                               CurrentPitStatus = pitStatus,
                               CurrentDriverStatus = driverStatus,
                               CurrentResultStatus = resultStatus
                           },
                   2026 => new LapData2026
                           {
                               LapDistance = lapDistance,
                               CurrentPitStatus = pitStatus,
                               CurrentDriverStatus = driverStatus,
                               CurrentResultStatus = resultStatus
                           },
                   _ => throw new ArgumentOutOfRangeException(nameof(gameVersion))
               };
    }

    /// <summary>
    /// Creates empty lap data of all cars of the given game version
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <returns>Lap data of all cars, every car is inactive</returns>
    public static ILapDataComplete CreateEmptyLapData(int gameVersion)
    {
        return gameVersion switch
               {
                   2021 => new LapDataComplete2021(),
                   2022 => new LapDataComplete2022(),
                   2023 => new LapDataComplete2023(),
                   2024 => new LapDataComplete2024(),
                   2025 => new LapDataComplete2025(),
                   2026 => new LapDataComplete2026(),
                   _ => throw new ArgumentOutOfRangeException(nameof(gameVersion))
               };
    }

    /// <summary>
    /// Stores a complete straight test shape of a track for a game version
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    public static void StoreTestShape(long trackDbId, long gameVersionDbId)
    {
        const int trackLength = 300;

        var recorder = new TrackShapeRecorder(trackDbId, trackLength);

        foreach (var lapDistance in Enumerable.Range(0, trackLength))
        {
            recorder.Builder.AddSample(new TrackShapeSample(lapDistance, lapDistance, 0f, 0f));
        }

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, recorder, gameVersionDbId), "The test shape must be stored!");
        }
    }

    #endregion // Methods
}