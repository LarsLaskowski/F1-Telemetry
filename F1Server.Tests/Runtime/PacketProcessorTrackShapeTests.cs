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

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Replays recorded sessions of every game version with decoded motion packets through the <see cref="PacketProcessor"/>
/// and verifies the learned track shape against the recorded car positions. The recordings contain the session,
/// participants, motion and lap data packets of a real session in the order they were received. To keep the sample
/// data small the frames are thinned to 2 - 3 Hz, which also covers recordings with a low packet rate, and every
/// recording ends shortly after the track shape was learned
/// </summary>
[TestClass]
public class PacketProcessorTrackShapeTests
{
    #region Static methods

    /// <summary>
    /// Creates a packet processor with its own application data
    /// </summary>
    /// <returns>Packet processor</returns>
    private static PacketProcessor CreatePacketProcessor()
    {
        var services = new ServiceCollection();

        services.AddSingleton(new F1ServerApplicationData());
        services.AddSingleton(new PacketAnalyzer());

        return new PacketProcessor(services.BuildServiceProvider(), true);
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

        return motionByFrame.Where(motion => lapDataByFrame.ContainsKey(motion.Key))
                            .SelectMany(motion => motion.Value.PacketData!.CarMotionData
                                                                         .Zip(lapDataByFrame[motion.Key].PacketData!.LapData)
                                                                         .Where(car => TrackShapeRecorder.IsOnRaceTrack(car.Second))
                                                                         .Select(car => (car.First.WorldPositionX, car.First.WorldPositionZ)))
                            .ToList();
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

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that the track shape learned from a recorded session follows the positions the cars drove on
    /// </summary>
    /// <param name="fileName">Name of the recording</param>
    /// <param name="trackId">Track id of the game</param>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [DataRow("F1-2021-Silverstone-OneShotQualifying.packets.gz", 7, 5896)]
    [DataRow("F1-2022-Austria-Qualifying1.packets.gz", 17, 4323)]
    [DataRow("F1-2023-Jeddah-Practice2.packets.gz", 29, 6175)]
    [DataRow("F1-2024-Suzuka-Qualifying3.packets.gz", 13, 5817)]
    [DataRow("F1-2025-Shanghai-Qualifying3.packets.gz", 2, 5441)]
    [DataRow("F1-2026-Melbourne-Practice1.packets.gz", 0, 5276)]
    public async Task PacketProcessorReplayRecordedSessionLearnsTrackShapeAsync(string fileName, int trackId, int trackLength)
    {
        var packets = ReadRecording(fileName);
        var track = GetOrAddTrack(trackId);

        long gameVersionDbId;

        using (var packetProcessor = CreatePacketProcessor())
        {
            foreach (var packet in packets)
            {
                packetProcessor.ProcessPacket(packet);
            }

            Assert.IsTrue(packetProcessor.Session?.TrackShapeRecorder?.IsFinished, $"{fileName}: The recording of the track shape must be finished!");

            gameVersionDbId = packetProcessor.CurrentGameInfo.DbId;
        }

        var points = await new TrackService().GetTrackShapeAsync(track.Id, gameVersionDbId).ConfigureAwait(false);

        Assert.IsNotNull(points, $"{fileName}: The track shape must be stored!");
        Assert.HasCount((int)Math.Ceiling(trackLength / TrackShapeBuilder.DefaultPointSpacing), points, $"{fileName}: The track shape must contain one point every 5 meters!");

        var pointDistances = Enumerable.Range(0, points.Count).Select(index => GetPointDistance(points, index)).ToList();
        var positionDistances = GetRecordedTrackPositions(packets).Select(position => GetDistanceToShape(points, position)).Order().ToList();

        Console.WriteLine($"{fileName}: length {pointDistances.Sum():F0}, max step {pointDistances.Max():F1}, closing {pointDistances[^1]:F1}, positions {positionDistances.Count}, p95 {positionDistances[(int)(positionDistances.Count * 0.95)]:F1}, max {positionDistances[^1]:F1}");

        Assert.AreEqual(trackLength, pointDistances.Sum(), trackLength * 0.03, $"{fileName}: The length of the outline must match the track length!");
        Assert.IsLessThan(10d, pointDistances[^1], $"{fileName}: The outline must be closed at the start/finish line!");
        Assert.IsLessThan(10d, positionDistances[(int)(positionDistances.Count * 0.95)], $"{fileName}: The recorded positions must lie on the outline!");
    }

    #endregion // Methods
}