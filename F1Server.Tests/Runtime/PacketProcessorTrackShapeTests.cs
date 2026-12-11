using System.Globalization;
using System.IO.Compression;

using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Cache;
using F1Server.Service.Runtime;
using F1Server.Service.Tracks;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Replays recorded sessions of every game version with decoded motion packets through the <see cref="PacketProcessor"/>
/// and verifies the outline the track shape recorder learned against the recorded car positions. The recordings contain
/// the session, participants, motion and lap data packets of a real session in the order they were received. To keep
/// the sample data small the frames are thinned to 2 - 3 Hz, which also covers recordings with a low packet rate. Every
/// recording ends before any car completes a lap, so no shape is stored: the outline is built from the builder of the
/// recorder without storing it. The live positions published at the end of the recording are verified against this
/// outline as well, the drivers and teams of the production seed data are added to the test database for this, so
/// every car is known with driver and team like on a real server
/// </summary>
[TestClass]
public class PacketProcessorTrackShapeTests
{
    #region Fields

    /// <summary>
    /// Guards the one-time addition of the seeded drivers and teams
    /// </summary>
    private static readonly Lock _seedLock = new();

    /// <summary>
    /// Were the seeded drivers and teams already added to the test database?
    /// </summary>
    private static bool _isSeedDataAdded;

    #endregion // Fields

    #region Static methods

    /// <summary>
    /// Adds the drivers and teams of the production seed data that are missing in the test database, the in-memory
    /// database does not apply the seed data
    /// </summary>
    private static void AddSeedDriversAndTeams()
    {
        lock (_seedLock)
        {
            if (_isSeedDataAdded)
            {
                return;
            }

            IModel model;

            using (var dbContext = new F1ServerDbContext())
            {
                model = dbContext.GetService<IDesignTimeModel>().Model;
            }

            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                var driverRepository = dbFactory.GetRepository<DriverRepository>();
                var teamRepository = dbFactory.GetRepository<TeamRepository>();

                foreach (var driver in model.FindEntityType(typeof(DriverEntity))!.GetSeedData())
                {
                    var driverGameId = (int)driver[nameof(DriverEntity.DriverGameId)]!;

                    if (DriverRepositoryCache.GetByGameId(driverGameId) is null)
                    {
                        driverRepository?.Add(new DriverEntity
                                              {
                                                  DriverGameId = driverGameId,
                                                  Name = (string)driver[nameof(DriverEntity.Name)]!,
                                                  DbIsHumanDriver = (int)driver[nameof(DriverEntity.DbIsHumanDriver)]!
                                              });
                    }
                }

                foreach (var team in model.FindEntityType(typeof(TeamEntity))!.GetSeedData())
                {
                    var teamGameId = (int)team[nameof(TeamEntity.TeamGameId)]!;

                    if (TeamRepositoryCache.GetByGameId(teamGameId) is null)
                    {
                        teamRepository?.Add(new TeamEntity
                                            {
                                                TeamGameId = teamGameId,
                                                Name = (string)team[nameof(TeamEntity.Name)]!
                                            });
                    }
                }
            }

            DriverRepositoryCache.Clear();
            TeamRepositoryCache.Clear();

            _isSeedDataAdded = true;
        }
    }

    /// <summary>
    /// Creates a packet processor with its own application data
    /// </summary>
    /// <param name="appData">Application data of the packet processor</param>
    /// <returns>Packet processor</returns>
    private static PacketProcessor CreatePacketProcessor(F1ServerApplicationData appData)
    {
        var services = new ServiceCollection();

        services.AddSingleton(appData);
        services.AddSingleton(new PacketAnalyzer());

        return new PacketProcessor(services.BuildServiceProvider(), true);
    }

    /// <summary>
    /// Replays a recording through a new packet processor, so every replay starts a new session
    /// </summary>
    /// <param name="packets">Packets of the recording</param>
    /// <returns>Track shape recorder of the session at the end of the recording and database id of the game version</returns>
    private static (TrackShapeRecorder? Recorder, long GameVersionDbId) ReplayRecording(List<ReceivedPacketData> packets)
    {
        using (var packetProcessor = CreatePacketProcessor(new F1ServerApplicationData()))
        {
            foreach (var packet in packets)
            {
                packetProcessor.ProcessPacket(packet);
            }

            return (packetProcessor.Session?.TrackShapeRecorder, packetProcessor.CurrentGameInfo.DbId);
        }
    }

    /// <summary>
    /// Removes the stored shape of a track for a game version through the repository, independent of the service under
    /// test, so the other tests of the track find no shape
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    private static void RemoveStoredShape(long trackDbId, long gameVersionDbId)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            dbFactory.GetRepository<TrackShapeRepository>()
                     ?.RemoveWhere(shape => shape.TrackId == trackDbId && shape.GameVersionId == gameVersionDbId);
        }
    }

    /// <summary>
    /// Returns the track with the given game track id, the track is added when the test database does not contain it yet
    /// </summary>
    /// <param name="trackId">Track id of the game</param>
    /// <returns>Track</returns>
    private static TrackEntity GetOrAddTrack(int trackId)
    {
        var track = TrackRepositoryCache.GetByTrackNumber(trackId);

        if (track is null)
        {
            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                track = new TrackEntity
                        {
                            TrackNumber = trackId,
                            Name = $"PacketProcessorTrackShapeTests Track {trackId}"
                        };

                Assert.IsTrue(dbFactory.GetRepository<TrackRepository>()?.Add(track), $"Track {trackId} could not be added to the database!");
            }

            TrackRepositoryCache.Clear();
        }

        return track;
    }

    /// <summary>
    /// Reads the packets of a recording, every packet is stored with a leading 16 bit length
    /// </summary>
    /// <param name="fileName">Name of the recording in the sample data</param>
    /// <returns>Packets in the order they were received</returns>
    private static List<ReceivedPacketData> ReadRecording(string fileName)
    {
        var packets = new List<ReceivedPacketData>();

        using (var fileStream = File.OpenRead(Path.Combine("SampleData", "TrackShape", fileName)))
        {
            using (var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress))
            {
                using (var reader = new BinaryReader(gzipStream))
                {
                    while (TryReadPacket(reader, out var packet))
                    {
                        packets.Add(packet);
                    }
                }
            }
        }

        return packets;
    }

    /// <summary>
    /// Reads the next packet of a recording
    /// </summary>
    /// <param name="reader">Reader of the recording</param>
    /// <param name="packet">Read packet</param>
    /// <returns><see langword="true"/> if a packet was read; <see langword="false"/> at the end of the recording</returns>
    private static bool TryReadPacket(BinaryReader reader, out ReceivedPacketData packet)
    {
        packet = new ReceivedPacketData();

        try
        {
            var length = reader.ReadUInt16();

            packet.SetRawData(reader.ReadBytes(length));

            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    /// <summary>
    /// Collects the recorded world positions of all cars on the race track, paired with the lap data of the same frame
    /// </summary>
    /// <param name="packets">Packets of the recording</param>
    /// <returns>Recorded positions as (X, Z)</returns>
    private static List<(float X, float Z)> GetRecordedTrackPositions(List<ReceivedPacketData> packets)
    {
        var packetAnalyzer = new PacketAnalyzer();
        var lapDataByFrame = new Dictionary<uint, LapData>();
        var motionByFrame = new Dictionary<uint, MotionData>();

        foreach (var packet in packets)
        {
            var packetData = packetAnalyzer.GetPacketData(packet);

            if (packetData is LapData lapData)
            {
                lapDataByFrame[lapData.PacketHeader.FrameIdentifier] = lapData;
            }
            else if (packetData is MotionData motionData)
            {
                motionByFrame[motionData.PacketHeader.FrameIdentifier] = motionData;
            }
        }

        return [
                   .. motionByFrame.Where(motion => lapDataByFrame.ContainsKey(motion.Key))
                                   .SelectMany(motion => motion.Value.PacketData!.CarMotionData
                                                                                .Zip(lapDataByFrame[motion.Key].PacketData!.LapData)
                                                                                .Where(car => TrackShapeRecorder.IsOnRaceTrack(car.Second))
                                                                                .Select(car => (car.First.WorldPositionX, car.First.WorldPositionZ)))
               ];
    }

    /// <summary>
    /// Distance of a position to the nearest point of the shape
    /// </summary>
    /// <param name="points">Points of the shape</param>
    /// <param name="position">Position</param>
    /// <returns>Distance in meters</returns>
    private static double GetDistanceToShape(List<TrackShapePointData> points, (float X, float Z) position)
    {
        return points.Min(point => Math.Sqrt(Math.Pow(point.PositionX - position.X, 2) + Math.Pow(point.PositionZ - position.Z, 2)));
    }

    /// <summary>
    /// Distance between two consecutive points of the closed shape
    /// </summary>
    /// <param name="points">Points of the shape</param>
    /// <param name="index">Index of the first point</param>
    /// <returns>Distance in meters</returns>
    private static double GetPointDistance(List<TrackShapePointData> points, int index)
    {
        var current = points[index];
        var next = points[(index + 1) % points.Count];

        return Math.Sqrt(Math.Pow(next.PositionX - current.PositionX, 2) + Math.Pow(next.PositionZ - current.PositionZ, 2));
    }

    /// <summary>
    /// Verifies the live positions published at the end of the recording: every car carries driver and team, the
    /// snapshot names the track and game version of the learned shape and the cars on the track lie on its outline
    /// </summary>
    /// <param name="fileName">Name of the recording</param>
    /// <param name="livePositions">Latest snapshot of the live positions</param>
    /// <param name="points">Points of the learned shape</param>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    private static void VerifyLivePositions(string fileName, LivePositionsData? livePositions, List<TrackShapePointData> points, long trackDbId, long gameVersionDbId)
    {
        Assert.IsNotNull(livePositions, $"{fileName}: The live positions must be published!");
        Assert.AreEqual(trackDbId, livePositions.TrackDbId, $"{fileName}: The live positions must name the track of the shape!");
        Assert.AreEqual(gameVersionDbId, livePositions.GameVersionDbId, $"{fileName}: The live positions must name the game version of the shape!");
        Assert.IsGreaterThanOrEqualTo(10, livePositions.Cars.Count, $"{fileName}: The live positions must contain every car of the session!");
        Assert.IsTrue(livePositions.Cars.All(car => string.IsNullOrWhiteSpace(car.DriverName) == false), $"{fileName}: Every car must carry the name of the driver!");
        Assert.IsTrue(livePositions.Cars.All(car => string.IsNullOrWhiteSpace(car.TeamName) == false), $"{fileName}: Every car must carry the name of the team!");

        var onTrackDistances = livePositions.Cars
                                            .Where(car => car.DriverStatus is DriverStatus.FlyingLap or DriverStatus.OnTrack)
                                            .Select(car => GetDistanceToShape(points, (car.PositionX, car.PositionZ)))
                                            .Order()
                                            .ToList();

        Console.WriteLine($"{fileName}: live cars {livePositions.Cars.Count}, on track {onTrackDistances.Count}, distances {string.Join(", ", onTrackDistances.Select(distance => distance.ToString("F1", CultureInfo.InvariantCulture)))}");

        Assert.IsNotEmpty(onTrackDistances, $"{fileName}: At least one car must be on the track at the end of the recording!");
        Assert.IsLessThan(10d, onTrackDistances[^1], $"{fileName}: The live positions of all cars on the track must lie on the outline!");
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a recorded session without a completed lap stores no track shape, and that the outline built from
    /// its recorder without storing it follows the positions the cars drove on
    /// </summary>
    /// <param name="fileName">Name of the recording</param>
    /// <param name="trackId">Track id of the game</param>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC8")]
    [DataRow("F1-2021-Silverstone-OneShotQualifying.packets.gz", 7, 5896)]
    [DataRow("F1-2022-Austria-Qualifying1.packets.gz", 17, 4323)]
    [DataRow("F1-2023-Jeddah-Practice2.packets.gz", 29, 6175)]
    [DataRow("F1-2024-Suzuka-Qualifying3.packets.gz", 13, 5817)]
    [DataRow("F1-2025-Shanghai-Qualifying3.packets.gz", 2, 5441)]
    [DataRow("F1-2026-Melbourne-Practice1.packets.gz", 0, 5276)]
    public async Task PacketProcessorReplayRecordedSessionStoresNoShapeAndBuildsOutlineAsync(string fileName, int trackId, int trackLength)
    {
        AddSeedDriversAndTeams();

        var packets = ReadRecording(fileName);
        var track = GetOrAddTrack(trackId);

        var appData = new F1ServerApplicationData();

        long gameVersionDbId;
        TrackShapeRecorder? recorder;

        using (var packetProcessor = CreatePacketProcessor(appData))
        {
            foreach (var packet in packets)
            {
                packetProcessor.ProcessPacket(packet);
            }

            recorder = packetProcessor.Session?.TrackShapeRecorder;
            gameVersionDbId = packetProcessor.CurrentGameInfo.DbId;
        }

        var storedPoints = await new TrackService().GetTrackShapeAsync(track.Id, gameVersionDbId).ConfigureAwait(false);

        Assert.IsNotNull(recorder, $"{fileName}: The session must record the track shape!");
        Assert.IsFalse(recorder.IsFinished, $"{fileName}: The recording of the track shape must continue without a completed lap!");
        Assert.IsNull(storedPoints, $"{fileName}: No track shape must be stored without a completed lap!");

        var points = recorder.Builder.Build();

        Assert.IsNotNull(points, $"{fileName}: The recorder must cover the whole track!");
        Assert.HasCount((int)Math.Ceiling(trackLength / TrackShapeBuilder.DefaultPointSpacing), points, $"{fileName}: The track shape must contain one point every 5 meters!");

        var pointDistances = Enumerable.Range(0, points.Count).Select(index => GetPointDistance(points, index)).ToList();
        var positionDistances = GetRecordedTrackPositions(packets).Select(position => GetDistanceToShape(points, position)).Order().ToList();

        Console.WriteLine($"{fileName}: length {pointDistances.Sum():F0}, max step {pointDistances.Max():F1}, closing {pointDistances[^1]:F1}, positions {positionDistances.Count}, p95 {positionDistances[(int)(positionDistances.Count * 0.95)]:F1}, max {positionDistances[^1]:F1}");

        Assert.AreEqual(trackLength, pointDistances.Sum(), trackLength * 0.03, $"{fileName}: The length of the outline must match the track length!");
        Assert.IsLessThan(10d, pointDistances[^1], $"{fileName}: The outline must be closed at the start/finish line!");
        Assert.IsLessThan(10d, positionDistances[(int)(positionDistances.Count * 0.95)], $"{fileName}: The recorded positions must lie on the outline!");

        VerifyLivePositions(fileName, appData.LivePositions, points, track.Id, gameVersionDbId);
    }

    /// <summary>
    /// Verifies that a session finding a stored shape at its start records no shape, and that the next session after the
    /// shape was deleted records the shape again
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC7")]
    public async Task PacketProcessorReplayAfterShapeDeleteRecordsShapeAgainAsync()
    {
        AddSeedDriversAndTeams();

        var packets = ReadRecording("F1-2022-Austria-Qualifying1.packets.gz");
        var track = GetOrAddTrack(17);

        var (firstRecorder, gameVersionDbId) = ReplayRecording(packets);

        try
        {
            Assert.IsNotNull(firstRecorder, "The first session must record the track shape!");

            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, firstRecorder, gameVersionDbId), "The shape of the first session must be stored!");
            }

            var (recorderWithStoredShape, _) = ReplayRecording(packets);

            var deletedShapes = await new TrackService().DeleteTrackShapeAsync(track.Id, gameVersionDbId).ConfigureAwait(false);

            var (recorderAfterDelete, _) = ReplayRecording(packets);

            Assert.IsNull(recorderWithStoredShape, "A session that finds the shape at its start must learn nothing!");
            Assert.AreEqual(1, deletedShapes, "The stored shape must be deleted!");
            Assert.IsNotNull(recorderAfterDelete, "The next session after the deletion must learn the shape again!");
        }
        finally
        {
            RemoveStoredShape(track.Id, gameVersionDbId);
        }
    }

    #endregion // Methods
}