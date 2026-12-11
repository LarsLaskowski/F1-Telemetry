using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Service.Tracks;

/// <summary>
/// Records the track shape of the current session. The game sends the world positions (motion packet) and the lap
/// distances (lap data packet) of the cars in separate packets, so both are paired by their frame identifier before a
/// position is handed over to the <see cref="TrackShapeBuilder"/>. Only positions of active cars on track outside the
/// pit lane are used. The shape is ready to be stored when the lap is covered and a car crossed the start/finish line
/// afterwards, so the last stretch of the first driven lap is recorded instead of being interpolated
/// </summary>
public class TrackShapeRecorder
{
    #region Constants

    /// <summary>
    /// Minimum share of the segments of the builder that must have a position before the shape is ready to be stored
    /// </summary>
    public const float MinFilledRatio = 0.9f;

    /// <summary>
    /// Minimum number of completed laps before the shape is ready to be stored
    /// </summary>
    public const int MinCompletedLaps = 2;

    /// <summary>
    /// Minimum distance in meters between two positions of the same car that are both taken over
    /// </summary>
    public const float MinSampleDistance = 0.5f;

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Last recorded lap distance per car index, used to detect a crossing of the start/finish line
    /// </summary>
    private readonly Dictionary<int, float> _lastLapDistances = [];

    /// <summary>
    /// Frame identifier of <see cref="_pendingMotion"/>
    /// </summary>
    private uint _pendingMotionFrame;

    /// <summary>
    /// Motion data of the cars, waiting for the lap data of the same frame
    /// </summary>
    private ICarMotionDataBase[]? _pendingMotion;

    /// <summary>
    /// Frame identifier of <see cref="_pendingLapData"/>
    /// </summary>
    private uint _pendingLapDataFrame;

    /// <summary>
    /// Lap data of the cars, waiting for the motion data of the same frame
    /// </summary>
    private ILapDataBase[]? _pendingLapData;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="trackLength">Length of the track in meters</param>
    public TrackShapeRecorder(long trackDbId, int trackLength)
    {
        TrackDbId = trackDbId;
        Builder = new TrackShapeBuilder(trackLength);
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Database id of the track
    /// </summary>
    public long TrackDbId { get; }

    /// <summary>
    /// Builder collecting the positions
    /// </summary>
    public TrackShapeBuilder Builder { get; }

    /// <summary>
    /// Is the recording finished, because the learned shape was stored or could not be stored? No further positions are recorded afterwards
    /// </summary>
    public bool IsFinished { get; set; }

    /// <summary>
    /// Is the learned shape ready to be stored? The lap is covered completely and a car crossed the start/finish line afterwards
    /// </summary>
    public bool IsReadyToStore { get; private set; }

    // Skeleton: removed with the implementation
#pragma warning disable S1144
    /// <summary>
    /// Number of laps a car completed across the start/finish line while recording
    /// </summary>
    public int CompletedLaps { get; private set; }
#pragma warning restore S1144

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Checks whether the position of a car with the given lap data describes the race track
    /// </summary>
    /// <param name="lapData">Lap data of the car</param>
    /// <returns><see langword="true"/> if the car is active, on track and not in the pit lane</returns>
    public static bool IsOnRaceTrack(ILapDataBase lapData)
    {
        return lapData.CurrentResultStatus == ResultStatus.Active
               && lapData.CurrentPitStatus == PitStatus.None
               && lapData.CurrentDriverStatus is DriverStatus.FlyingLap or DriverStatus.InLap or DriverStatus.OutLap or DriverStatus.OnTrack;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Adds the motion data of a frame
    /// </summary>
    /// <param name="frameIdentifier">Frame identifier of the packet</param>
    /// <param name="motionData">Motion data of all cars</param>
    /// <returns>Number of positions taken over</returns>
    public int AddMotion(uint frameIdentifier, IMotionBase motionData)
    {
        if (IsFinished)
        {
            return 0;
        }

        _pendingMotionFrame = frameIdentifier;
        _pendingMotion = motionData.CarMotionData;

        return PairFrame();
    }

    /// <summary>
    /// Adds the lap data of a frame
    /// </summary>
    /// <param name="frameIdentifier">Frame identifier of the packet</param>
    /// <param name="lapData">Lap data of all cars</param>
    /// <returns>Number of positions taken over</returns>
    public int AddLapData(uint frameIdentifier, ILapDataComplete lapData)
    {
        if (IsFinished)
        {
            return 0;
        }

        _pendingLapDataFrame = frameIdentifier;
        _pendingLapData = lapData.LapData;

        return PairFrame();
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Marks the shape as ready to store, when the car crossed the start/finish line while the lap is covered completely.
    /// A crossing is a drop of the lap distance by more than half of the track length, a flashback only moves the car back a little
    /// </summary>
    /// <param name="carIndex">Index of the car</param>
    /// <param name="lapDistance">Current lap distance of the car</param>
    private void CheckStartLineCrossing(int carIndex, float lapDistance)
    {
        if (_lastLapDistances.TryGetValue(carIndex, out var lastLapDistance)
            && lastLapDistance - lapDistance > Builder.TrackLength / 2f
            && Builder.IsComplete)
        {
            IsReadyToStore = true;
        }

        _lastLapDistances[carIndex] = lapDistance;
    }

    /// <summary>
    /// Hands the positions over to the builder as soon as motion and lap data of the same frame are available
    /// </summary>
    /// <returns>Number of positions taken over</returns>
    private int PairFrame()
    {
        if (_pendingMotion is null
            || _pendingLapData is null
            || _pendingMotionFrame != _pendingLapDataFrame)
        {
            return 0;
        }

        var acceptedSamples = 0;
        var carCount = Math.Min(_pendingMotion.Length, _pendingLapData.Length);

        for (var carIndex = 0; carIndex < carCount; carIndex++)
        {
            var lapData = _pendingLapData[carIndex];
            var motionData = _pendingMotion[carIndex];

            if (lapData is null
                || motionData is null
                || IsOnRaceTrack(lapData) == false)
            {
                // A car leaving the race track, e.g. into the pit lane, must not count as crossing the start/finish line
                _lastLapDistances.Remove(carIndex);

                continue;
            }

            if (Builder.AddSample(new TrackShapeSample(lapData.LapDistance, motionData.WorldPositionX, motionData.WorldPositionY, motionData.WorldPositionZ)))
            {
                acceptedSamples++;
            }

            CheckStartLineCrossing(carIndex, lapData.LapDistance);
        }

        // Every frame is used only once
        _pendingMotion = null;
        _pendingLapData = null;

        return acceptedSamples;
    }

    #endregion // Private methods
}