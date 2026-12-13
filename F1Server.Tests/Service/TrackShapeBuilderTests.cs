using F1Server.Data;
using F1Server.Service.Tracks;

namespace F1Server.Tests.Service;

/// <summary>
/// Contains unit tests verifying that the <see cref="TrackShapeBuilder"/> learns a closed track outline from car
/// positions ordered by their lap distance. The tests use a circular track, its circumference is the track length,
/// so every learned point must lie on the circle at the angle given by its lap distance
/// </summary>
[TestClass]
public class TrackShapeBuilderTests
{
    #region Constants

    /// <summary>
    /// Length of the synthetic circular track in meters
    /// </summary>
    private const int TrackLength = 1000;

    /// <summary>
    /// Height of the synthetic track in meters
    /// </summary>
    private const float TrackHeight = 12.5f;

    /// <summary>
    /// Allowed deviation in meters of a learned point from the circle when the positions are dense, the smoothing of the
    /// outline pulls the points of this small circle about 0.16 meters inwards
    /// </summary>
    private const double DenseTolerance = 0.25;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Radius of a circular track with the given length
    /// </summary>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <returns>Radius in meters</returns>
    private static double GetRadius(int trackLength)
    {
        return trackLength / (2 * Math.PI);
    }

    /// <summary>
    /// Creates the position on a circular track at the given lap distance
    /// </summary>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <param name="lapDistance">Lap distance in meters</param>
    /// <returns>Sample on the circle</returns>
    private static TrackShapeSample CreateCircleSample(int trackLength, float lapDistance)
    {
        var radius = GetRadius(trackLength);
        var angle = 2 * Math.PI * lapDistance / trackLength;

        return new TrackShapeSample(lapDistance, (float)(radius * Math.Cos(angle)), TrackHeight, (float)(radius * Math.Sin(angle)));
    }

    /// <summary>
    /// Creates positions on a circular track every <paramref name="step"/> meters
    /// </summary>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <param name="step">Distance between two positions in meters</param>
    /// <param name="firstLapDistance">Lap distance of the first position</param>
    /// <returns>Samples ordered by lap distance</returns>
    private static List<TrackShapeSample> CreateCircleSamples(int trackLength, float step, float firstLapDistance = 0f)
    {
        var samples = new List<TrackShapeSample>();

        for (var lapDistance = firstLapDistance; lapDistance < trackLength; lapDistance += step)
        {
            samples.Add(CreateCircleSample(trackLength, lapDistance));
        }

        return samples;
    }

    /// <summary>
    /// Creates a builder and adds all given samples
    /// </summary>
    /// <param name="samples">Samples</param>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <returns>Builder containing the samples</returns>
    private static TrackShapeBuilder CreateBuilder(IEnumerable<TrackShapeSample> samples, int trackLength = TrackLength)
    {
        var builder = new TrackShapeBuilder(trackLength);

        foreach (var sample in samples)
        {
            builder.AddSample(sample);
        }

        return builder;
    }

    /// <summary>
    /// Largest distance of the points from the circle of the given track length
    /// </summary>
    /// <param name="points">Points</param>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <returns>Largest deviation in meters</returns>
    private static double GetLargestRadiusDeviation(List<TrackShapePointData> points, int trackLength = TrackLength)
    {
        var radius = GetRadius(trackLength);

        return points.Max(point => Math.Abs(radius - Math.Sqrt((point.PositionX * point.PositionX) + (point.PositionZ * point.PositionZ))));
    }

    /// <summary>
    /// Largest distance of the points from the circle position belonging to their lap distance
    /// </summary>
    /// <param name="points">Points</param>
    /// <returns>Largest deviation in meters</returns>
    private static double GetLargestPositionDeviation(List<TrackShapePointData> points)
    {
        return points.Max(point =>
                          {
                              var expected = CreateCircleSample(TrackLength, point.LapDistance);

                              return Math.Sqrt(Math.Pow(expected.PositionX - point.PositionX, 2) + Math.Pow(expected.PositionZ - point.PositionZ, 2));
                          });
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a densely covered lap is turned into one point every 5 meters, starting at the start/finish line
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildDenseLapReturnsOnePointEveryFiveMeters()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 1f));

        var points = builder.Build();

        Assert.IsNotNull(points, "A completely covered lap must produce a track shape!");
        Assert.HasCount(TrackLength / 5, points, "The track shape must contain one point every 5 meters!");
        Assert.AreSequenceEqual(Enumerable.Range(0, TrackLength / 5), points.Select(point => point.PointIndex), "The points must be numbered consecutively from the start/finish line!");
        Assert.AreSequenceEqual(Enumerable.Range(0, TrackLength / 5).Select(index => index * 5f), points.Select(point => point.LapDistance), "The points must be placed every 5 meters of lap distance!");
    }

    /// <summary>
    /// Verifies that every learned point lies on the driven line at the position belonging to its lap distance
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildDenseLapPointsFollowTheDrivenLine()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 1f));

        var points = builder.Build();

        Assert.IsNotNull(points, "A completely covered lap must produce a track shape!");
        Assert.IsLessThan(DenseTolerance, GetLargestPositionDeviation(points), "Every point must lie at the position of its lap distance!");

        var offendingPointIndexes = Enumerable.Range(0, points.Count)
                                              .Where(index => Math.Abs(points[index].PositionY - TrackHeight) >= DenseTolerance)
                                              .ToList();

        Assert.IsEmpty(offendingPointIndexes, $"The height of the points must be taken over, wrong at the point indexes {string.Join(", ", offendingPointIndexes)}!");
    }

    /// <summary>
    /// Verifies that the outline is closed: the last point is followed by the first point at the regular spacing
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildDenseLapOutlineIsClosed()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 1f));

        var points = builder.Build();

        Assert.IsNotNull(points, "A completely covered lap must produce a track shape!");

        var closingDistance = Math.Sqrt(Math.Pow(points[^1].PositionX - points[0].PositionX, 2) + Math.Pow(points[^1].PositionZ - points[0].PositionZ, 2));

        Assert.AreEqual(5d, closingDistance, 0.01, "The last point must connect to the first point like all other consecutive points!");
    }

    /// <summary>
    /// Verifies that the first point is interpolated across the start/finish line when no position was recorded at lap distance 0
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildNoPositionAtStartLineInterpolatesAcrossStartLine()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 7f, 3f));

        var points = builder.Build();

        Assert.IsNotNull(points, "A covered lap must produce a track shape!");
        Assert.AreEqual(GetRadius(TrackLength), points[0].PositionX, 0.2, "The first point must lie on the start/finish line!");
        Assert.AreEqual(0d, points[0].PositionZ, 0.2, "The first point must lie on the start/finish line!");
    }

    /// <summary>
    /// Verifies that sparse positions, as recorded with a low packet rate at high speed, are interpolated to the regular spacing
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildSparseLapInterpolatesBetweenPositions()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 30f));

        var points = builder.Build();

        Assert.IsNotNull(points, "A lap with positions every 30 meters must produce a track shape!");
        Assert.HasCount(TrackLength / 5, points, "Sparse positions must be resampled to one point every 5 meters!");
        Assert.IsLessThan(1d, GetLargestRadiusDeviation(points), "Interpolated points must stay close to the driven line!");
    }

    /// <summary>
    /// Verifies that the result does not depend on the order in which the positions arrive
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildReversedPositionOrderReturnsSameShape()
    {
        var samples = CreateCircleSamples(TrackLength, 1.5f);
        var orderedBuilder = CreateBuilder(samples);
        var reversedBuilder = CreateBuilder(Enumerable.Reverse(samples));

        var orderedPoints = orderedBuilder.Build();
        var reversedPoints = reversedBuilder.Build();

        Assert.IsNotNull(orderedPoints, "The ordered positions must produce a track shape!");
        Assert.IsNotNull(reversedPoints, "The reversed positions must produce a track shape!");
        Assert.AreSequenceEqual(orderedPoints.Select(point => (point.PositionX, point.PositionZ)), reversedPoints.Select(point => (point.PositionX, point.PositionZ)), "The order of the positions must not change the track shape!");
    }

    /// <summary>
    /// Verifies that a single outlier, e.g. a car spinning off the track, does not distort the shape
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildSingleOutlierIsIgnored()
    {
        var samples = CreateCircleSamples(TrackLength, 1f);

        samples.Add(new TrackShapeSample(50.5f, 500f, TrackHeight, -500f));

        var builder = CreateBuilder(samples);

        var points = builder.Build();

        Assert.IsNotNull(points, "A completely covered lap must produce a track shape!");
        Assert.IsLessThan(DenseTolerance, GetLargestPositionDeviation(points), "An outlier must not move a point away from the driven line!");
    }

    /// <summary>
    /// Verifies the completeness check: a stretch without positions is only accepted up to the maximum gap
    /// </summary>
    /// <param name="gapLength">Length of the stretch without positions in meters</param>
    /// <param name="isComplete">Expected completeness</param>
    [TestMethod]
    [DataRow(40f, true)]
    [DataRow(50f, true)]
    [DataRow(60f, false)]
    [DataRow(500f, false)]
    public void TrackShapeBuilderIsCompleteGapLengthReturnsExpectedResult(float gapLength, bool isComplete)
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 1f).Where(sample => sample.LapDistance < 300f || sample.LapDistance >= 300f + gapLength));

        Assert.AreEqual(isComplete, builder.IsComplete, $"A gap of {gapLength} meters must lead to completeness {isComplete}!");
    }

    /// <summary>
    /// Verifies that a gap across the start/finish line is detected, the lap is a closed loop
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderIsCompleteGapAcrossStartLineReturnsFalse()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 1f).Where(sample => sample.LapDistance >= 30f && sample.LapDistance < TrackLength - 30f));

        Assert.IsFalse(builder.IsComplete, "A gap of 60 meters across the start/finish line must not be accepted!");
    }

    /// <summary>
    /// Verifies that an incompletely covered lap produces no track shape
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildHalfLapReturnsNull()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 1f).Where(sample => sample.LapDistance < TrackLength / 2f));

        var points = builder.Build();

        Assert.IsNull(points, "Half a lap must not produce a track shape!");
    }

    /// <summary>
    /// Verifies that an empty builder is not complete
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderIsCompleteWithoutPositionsReturnsFalse()
    {
        var builder = new TrackShapeBuilder(TrackLength);

        Assert.IsFalse(builder.IsComplete, "A builder without positions must not be complete!");
        Assert.IsNull(builder.Build(), "A builder without positions must not produce a track shape!");
    }

    /// <summary>
    /// Verifies that positions outside of the lap are rejected, e.g. the negative lap distance before the first start/finish line crossing
    /// </summary>
    /// <param name="lapDistance">Lap distance in meters</param>
    [TestMethod]
    [DataRow(-0.1f)]
    [DataRow(-250f)]
    [DataRow(1000f)]
    [DataRow(1500f)]
    [DataRow(float.NaN)]
    public void TrackShapeBuilderAddSampleOutsideOfLapReturnsFalse(float lapDistance)
    {
        var builder = new TrackShapeBuilder(TrackLength);

        var isAdded = builder.AddSample(new TrackShapeSample(lapDistance, 1f, 2f, 3f));

        Assert.IsFalse(isAdded, $"A position at lap distance {lapDistance} must be rejected!");
        Assert.AreEqual(0, builder.SampleCount, "A rejected position must not be counted!");
    }

    /// <summary>
    /// Verifies that positions with invalid coordinates are rejected
    /// </summary>
    /// <param name="positionX">World position X</param>
    /// <param name="positionY">World position Y</param>
    /// <param name="positionZ">World position Z</param>
    [TestMethod]
    [DataRow(float.NaN, 0f, 0f)]
    [DataRow(0f, float.PositiveInfinity, 0f)]
    [DataRow(0f, 0f, float.NegativeInfinity)]
    public void TrackShapeBuilderAddSampleInvalidCoordinateReturnsFalse(float positionX, float positionY, float positionZ)
    {
        var builder = new TrackShapeBuilder(TrackLength);

        var isAdded = builder.AddSample(new TrackShapeSample(10f, positionX, positionY, positionZ));

        Assert.IsFalse(isAdded, "A position with an invalid coordinate must be rejected!");
    }

    /// <summary>
    /// Verifies that a new position for a full segment replaces the oldest one, so later laps outvote an early outlier:
    /// the segment of 10 - 15 meters first gets 32 outliers 100 meters off the line, then 17 positions on the line, so
    /// it holds 15 outliers and 17 positions on the line and its median lies on the line
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TrackShapeBuilderAddSampleFullSegmentReplacesOldestPosition()
    {
        var onLine = CreateCircleSample(TrackLength, 12f);
        var outlier = new TrackShapeSample(onLine.LapDistance, onLine.PositionX + 100f, onLine.PositionY, onLine.PositionZ);
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 1f).Where(sample => sample.LapDistance < 10f || sample.LapDistance >= 15f)
                                                                        .Concat(Enumerable.Repeat(outlier, TrackShapeBuilder.MaxSamplesPerSegment))
                                                                        .Concat(Enumerable.Repeat(onLine, 16)));

        var isAdded = builder.AddSample(onLine);

        var points = builder.Build();

        Assert.IsTrue(isAdded, "A position for a full segment must be taken over!");
        Assert.IsNotNull(points, "A completely covered lap must produce a track shape!");
        Assert.IsLessThan(DenseTolerance, GetLargestPositionDeviation(points), "The newer positions must replace the oldest outliers of the full segment!");
    }

    /// <summary>
    /// Verifies that the positions of a segment are limited, so a long session does not grow the memory without bounds,
    /// and that the number of positions counts the positions held, which the outline is built from
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TrackShapeBuilderAddSampleFullSegmentKeepsSampleCount()
    {
        var builder = CreateBuilder(Enumerable.Repeat(CreateCircleSample(TrackLength, 12f), 2 * TrackShapeBuilder.MaxSamplesPerSegment));

        var isAdded = builder.AddSample(CreateCircleSample(TrackLength, 13f));

        Assert.IsTrue(isAdded, "A position for a full segment must be taken over!");
        Assert.AreEqual(TrackShapeBuilder.MaxSamplesPerSegment, builder.SampleCount, "A segment must never hold more than the maximum number of positions!");
        Assert.AreEqual(1, builder.FilledSegments, "All positions belong to the same segment!");
    }

    /// <summary>
    /// Verifies the share of filled segments: 50 of the 200 segments of 5 meters hold a position
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void TrackShapeBuilderFilledRatioReturnsShareOfFilledSegments()
    {
        var builder = CreateBuilder(CreateCircleSamples(TrackLength, 20f, 2.5f));

        var filledRatio = builder.FilledRatio;

        Assert.AreEqual(50, builder.FilledSegments, "Every fourth segment must hold a position!");
        Assert.AreEqual(0.25f, filledRatio, 1e-6f, "The filled ratio must be the share of the segments with a position!");
    }

    /// <summary>
    /// Verifies that a track length which is no multiple of the point spacing keeps the last, shorter segment
    /// </summary>
    [TestMethod]
    public void TrackShapeBuilderBuildTrackLengthNoMultipleOfSpacingKeepsLastSegment()
    {
        const int oddTrackLength = 1003;

        var builder = CreateBuilder(CreateCircleSamples(oddTrackLength, 1f), oddTrackLength);

        var points = builder.Build();

        Assert.AreEqual(201, builder.SegmentCount, "The last 3 meters must form their own segment!");
        Assert.IsNotNull(points, "A completely covered lap must produce a track shape!");
        Assert.AreEqual(1000f, points[^1].LapDistance, "The last point must be placed at 1000 meters!");
        Assert.IsLessThan(DenseTolerance, GetLargestRadiusDeviation(points, oddTrackLength), "Every point must lie on the driven line!");
    }

    /// <summary>
    /// Verifies that invalid builder parameters are rejected
    /// </summary>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <param name="pointSpacing">Distance between two points in meters</param>
    /// <param name="maxGap">Maximum gap in meters</param>
    [TestMethod]
    [DataRow(0, 5f, 50f)]
    [DataRow(-1, 5f, 50f)]
    [DataRow(1000, 0f, 50f)]
    [DataRow(1000, 5f, 0f)]
    public void TrackShapeBuilderConstructorInvalidParameterThrowsException(int trackLength, float pointSpacing, float maxGap)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TrackShapeBuilder(trackLength, pointSpacing, maxGap), "Invalid builder parameters must be rejected!");
    }

    #endregion // Methods
}