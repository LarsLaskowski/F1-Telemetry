using F1Server.Data;

namespace F1Server.Service.Tracks;

/// <summary>
/// Learns the closed outline of a track from car positions. The positions are grouped by their lap distance into
/// segments of <see cref="PointSpacing"/> meters, the median position of every segment is taken to suppress outliers
/// (spins, different racing lines of several cars) and the resulting anchors are resampled to one point every
/// <see cref="PointSpacing"/> meters, starting at the start/finish line, and smoothed with a short moving average
/// </summary>
public class TrackShapeBuilder
{
    #region Constants

    /// <summary>
    /// Default distance between two shape points in meters
    /// </summary>
    public const float DefaultPointSpacing = 5f;

    /// <summary>
    /// Default length in meters of the largest stretch of the track that may be without any position, this stretch is
    /// interpolated linearly
    /// </summary>
    public const float DefaultMaxGap = 50f;

    /// <summary>
    /// Maximum number of positions kept per segment, further positions do not improve the median noticeably. A full
    /// segment drops its oldest position for a new one
    /// </summary>
    public const int MaxSamplesPerSegment = 32;

    /// <summary>
    /// Number of neighbouring points on each side that are averaged with a point. Several cars drive different lines,
    /// so neighbouring segments can be dominated by different cars; the moving average removes this zigzag
    /// </summary>
    public const int SmoothingRadius = 2;

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Collected positions, one queue per segment of <see cref="PointSpacing"/> meters, the oldest position first
    /// </summary>
    private readonly Queue<TrackShapeSample>[] _segments;

    /// <summary>
    /// Maximum number of consecutive segments without any position
    /// </summary>
    private readonly int _maxGapSegments;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor using <see cref="DefaultPointSpacing"/> and <see cref="DefaultMaxGap"/>
    /// </summary>
    /// <param name="trackLength">Length of the track in meters</param>
    public TrackShapeBuilder(int trackLength)
        : this(trackLength, DefaultPointSpacing, DefaultMaxGap)
    {
    }

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="trackLength">Length of the track in meters</param>
    /// <param name="pointSpacing">Distance between two shape points in meters</param>
    /// <param name="maxGap">Length in meters of the largest stretch of the track that may be without any position</param>
    /// <exception cref="ArgumentOutOfRangeException">Track length, point spacing or maximum gap is not positive</exception>
    public TrackShapeBuilder(int trackLength, float pointSpacing, float maxGap)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trackLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pointSpacing);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxGap);

        TrackLength = trackLength;
        PointSpacing = pointSpacing;

        var segmentCount = (int)Math.Ceiling(trackLength / pointSpacing);

        _segments = new Queue<TrackShapeSample>[segmentCount];
        _maxGapSegments = (int)(maxGap / pointSpacing);
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Length of the track in meters
    /// </summary>
    public int TrackLength { get; }

    /// <summary>
    /// Distance between two shape points in meters
    /// </summary>
    public float PointSpacing { get; }

    /// <summary>
    /// Number of segments, this is also the number of points of the built shape
    /// </summary>
    public int SegmentCount => _segments.Length;

    /// <summary>
    /// Number of segments with at least one position
    /// </summary>
    public int FilledSegments { get; private set; }

    /// <summary>
    /// Number of positions currently held, a full segment replaces its oldest position and keeps its count
    /// </summary>
    public int SampleCount { get; private set; }

    /// <summary>
    /// Is the whole lap covered without a gap larger than the allowed maximum gap?
    /// </summary>
    public bool IsComplete { get; private set; }

    /// <summary>
    /// Share of the segments with at least one position, between 0 and 1
    /// </summary>
    public float FilledRatio => FilledSegments / (float)SegmentCount;

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Adds a car position
    /// </summary>
    /// <param name="sample">Position with lap distance</param>
    /// <returns><see langword="true"/> if the position was taken over; <see langword="false"/> if the lap distance lies outside the lap or a coordinate is not a number; a full segment drops its oldest position for the new one</returns>
    public bool AddSample(TrackShapeSample sample)
    {
        if (IsValidSample(sample) == false)
        {
            return false;
        }

        var segmentIndex = Math.Min((int)(sample.LapDistance / PointSpacing), _segments.Length - 1);
        var segment = _segments[segmentIndex];

        if (segment is null)
        {
            segment = new Queue<TrackShapeSample>();

            _segments[segmentIndex] = segment;

            FilledSegments++;

            // The gaps only change when a segment gets its first position
            IsComplete = GetLargestGap() <= _maxGapSegments;
        }

        if (segment.Count >= MaxSamplesPerSegment)
        {
            segment.Dequeue();

            SampleCount--;
        }

        segment.Enqueue(sample);

        SampleCount++;

        return true;
    }

    /// <summary>
    /// Builds the closed track outline
    /// </summary>
    /// <returns>One point every <see cref="PointSpacing"/> meters starting at lap distance 0; <see langword="null"/> if the lap is not completely covered yet (see <see cref="IsComplete"/>)</returns>
    public List<TrackShapePointData>? Build()
    {
        if (IsComplete == false)
        {
            return null;
        }

        var anchors = GetAnchors();
        var points = new List<TrackShapePointData>(_segments.Length);
        var nextAnchorIndex = 0;

        for (var pointIndex = 0; pointIndex < _segments.Length; pointIndex++)
        {
            var lapDistance = pointIndex * PointSpacing;

            while (nextAnchorIndex < anchors.Count && anchors[nextAnchorIndex].LapDistance <= lapDistance)
            {
                nextAnchorIndex++;
            }

            // The outline is closed, so the anchors before the first and after the last one wrap around the lap
            var previous = nextAnchorIndex == 0
                               ? ShiftLapDistance(anchors[^1], -TrackLength)
                               : anchors[nextAnchorIndex - 1];
            var next = nextAnchorIndex == anchors.Count
                           ? ShiftLapDistance(anchors[0], TrackLength)
                           : anchors[nextAnchorIndex];

            points.Add(Interpolate(pointIndex, lapDistance, previous, next));
        }

        return Smooth(points);
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Calculates the median of the given values
    /// </summary>
    /// <param name="values">Values, the list is sorted by this method</param>
    /// <returns>Median</returns>
    private static float GetMedian(List<float> values)
    {
        values.Sort();

        var middle = values.Count / 2;

        return values.Count % 2 == 0
                   ? (values[middle - 1] + values[middle]) / 2f
                   : values[middle];
    }

    /// <summary>
    /// Moves a sample by the given lap distance, used to wrap an anchor around the start/finish line
    /// </summary>
    /// <param name="sample">Sample</param>
    /// <param name="offset">Lap distance offset in meters</param>
    /// <returns>Shifted sample</returns>
    private static TrackShapeSample ShiftLapDistance(TrackShapeSample sample, float offset)
    {
        return new TrackShapeSample(sample.LapDistance + offset, sample.PositionX, sample.PositionY, sample.PositionZ);
    }

    /// <summary>
    /// Interpolates the position between two anchors linearly
    /// </summary>
    /// <param name="pointIndex">Index of the point</param>
    /// <param name="lapDistance">Lap distance of the point</param>
    /// <param name="previous">Anchor before the point</param>
    /// <param name="next">Anchor after the point</param>
    /// <returns>Interpolated point</returns>
    private static TrackShapePointData Interpolate(int pointIndex, float lapDistance, TrackShapeSample previous, TrackShapeSample next)
    {
        var range = next.LapDistance - previous.LapDistance;
        var ratio = range > 0f
                        ? (lapDistance - previous.LapDistance) / range
                        : 0f;

        return new TrackShapePointData
               {
                   PointIndex = pointIndex,
                   LapDistance = lapDistance,
                   PositionX = previous.PositionX + ((next.PositionX - previous.PositionX) * ratio),
                   PositionY = previous.PositionY + ((next.PositionY - previous.PositionY) * ratio),
                   PositionZ = previous.PositionZ + ((next.PositionZ - previous.PositionZ) * ratio)
               };
    }

    /// <summary>
    /// Smooths the closed outline with a moving average over <see cref="SmoothingRadius"/> points on each side
    /// </summary>
    /// <param name="points">Resampled points</param>
    /// <returns>Smoothed points with unchanged index and lap distance</returns>
    private static List<TrackShapePointData> Smooth(List<TrackShapePointData> points)
    {
        var windowSize = (2 * SmoothingRadius) + 1;

        return [
                   .. points.Select(point =>
                                    {
                                        var window = Enumerable.Range(point.PointIndex - SmoothingRadius, windowSize)
                                                               .Select(index => points[((index % points.Count) + points.Count) % points.Count])
                                                               .ToList();

                                        return new TrackShapePointData
                                               {
                                                   PointIndex = point.PointIndex,
                                                   LapDistance = point.LapDistance,
                                                   PositionX = window.Average(neighbour => neighbour.PositionX),
                                                   PositionY = window.Average(neighbour => neighbour.PositionY),
                                                   PositionZ = window.Average(neighbour => neighbour.PositionZ)
                                               };
                                    })
               ];
    }

    /// <summary>
    /// Checks whether the sample lies inside the lap and has valid coordinates
    /// </summary>
    /// <param name="sample">Sample</param>
    /// <returns><see langword="true"/> if the sample can be used</returns>
    private bool IsValidSample(TrackShapeSample sample)
    {
        return sample.LapDistance >= 0f
               && sample.LapDistance < TrackLength
               && float.IsFinite(sample.PositionX)
               && float.IsFinite(sample.PositionY)
               && float.IsFinite(sample.PositionZ);
    }

    /// <summary>
    /// Determines the largest number of consecutive segments without any position, the lap is treated as closed loop
    /// </summary>
    /// <returns>Largest gap in segments, <see cref="SegmentCount"/> if no segment has a position yet</returns>
    private int GetLargestGap()
    {
        if (FilledSegments == 0)
        {
            return _segments.Length;
        }

        var firstFilled = Array.FindIndex(_segments, segment => segment is not null);
        var largestGap = 0;
        var currentGap = 0;

        for (var offset = 1; offset <= _segments.Length; offset++)
        {
            if (_segments[(firstFilled + offset) % _segments.Length] is null)
            {
                currentGap++;

                largestGap = Math.Max(largestGap, currentGap);
            }
            else
            {
                currentGap = 0;
            }
        }

        return largestGap;
    }

    /// <summary>
    /// Creates one anchor per filled segment from the median lap distance and median position of its samples
    /// </summary>
    /// <returns>Anchors ordered by lap distance</returns>
    private List<TrackShapeSample> GetAnchors()
    {
        var anchors = new List<TrackShapeSample>(FilledSegments);

        foreach (var segment in _segments.Where(segment => segment is not null))
        {
            anchors.Add(new TrackShapeSample(GetMedian([.. segment.Select(sample => sample.LapDistance)]),
                                             GetMedian([.. segment.Select(sample => sample.PositionX)]),
                                             GetMedian([.. segment.Select(sample => sample.PositionY)]),
                                             GetMedian([.. segment.Select(sample => sample.PositionZ)])));
        }

        return anchors;
    }

    #endregion // Private methods
}