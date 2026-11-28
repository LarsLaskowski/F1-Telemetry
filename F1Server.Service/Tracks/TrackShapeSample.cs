namespace F1Server.Service.Tracks;

/// <summary>
/// World position of a car together with the lap distance it was recorded at
/// </summary>
public readonly struct TrackShapeSample
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="lapDistance">Lap distance in meters</param>
    /// <param name="positionX">World position X in meters</param>
    /// <param name="positionY">World position Y (height) in meters</param>
    /// <param name="positionZ">World position Z in meters</param>
    public TrackShapeSample(float lapDistance, float positionX, float positionY, float positionZ)
    {
        LapDistance = lapDistance;
        PositionX = positionX;
        PositionY = positionY;
        PositionZ = positionZ;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Lap distance in meters
    /// </summary>
    public float LapDistance { get; }

    /// <summary>
    /// World position X in meters
    /// </summary>
    public float PositionX { get; }

    /// <summary>
    /// World position Y (height) in meters
    /// </summary>
    public float PositionY { get; }

    /// <summary>
    /// World position Z in meters
    /// </summary>
    public float PositionZ { get; }

    #endregion // Properties
}