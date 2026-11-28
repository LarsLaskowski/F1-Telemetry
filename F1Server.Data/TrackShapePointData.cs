namespace F1Server.Data;

/// <summary>
/// Single point of a learned track shape in world coordinates
/// </summary>
public class TrackShapePointData
{
    #region Properties

    /// <summary>
    /// Position of the point within the closed outline, starting with 0 at the start/finish line
    /// </summary>
    public int PointIndex { get; set; }

    /// <summary>
    /// Lap distance of the point in meters
    /// </summary>
    public float LapDistance { get; set; }

    /// <summary>
    /// World position X in meters
    /// </summary>
    public float PositionX { get; set; }

    /// <summary>
    /// World position Y (height) in meters
    /// </summary>
    public float PositionY { get; set; }

    /// <summary>
    /// World position Z in meters
    /// </summary>
    public float PositionZ { get; set; }

    #endregion // Properties
}