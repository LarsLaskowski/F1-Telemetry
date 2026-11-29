using F1Server.Core.Enumerations;

namespace F1Server.Data;

/// <summary>
/// Live position of one car in the world coordinates of the game, X and Z span the ground plane of the track
/// </summary>
public class LiveCarPositionData
{
    #region Properties

    /// <summary>
    /// Index of the car in the game packets
    /// </summary>
    public int ArrayIndex { get; init; }

    /// <summary>
    /// Name of the driver
    /// </summary>
    public string DriverName { get; init; } = string.Empty;

    /// <summary>
    /// Name of the team
    /// </summary>
    public string TeamName { get; init; } = string.Empty;

    /// <summary>
    /// Race number of the car
    /// </summary>
    public int CarNumber { get; init; }

    /// <summary>
    /// Current position in the session, 0 if not known yet
    /// </summary>
    public int CarPosition { get; init; }

    /// <summary>
    /// Current driver status, e.g. in garage or on a flying lap
    /// </summary>
    public DriverStatus DriverStatus { get; init; }

    /// <summary>
    /// Is this the car of the player?
    /// </summary>
    public bool IsPlayer { get; init; }

    /// <summary>
    /// World position X in meters
    /// </summary>
    public float PositionX { get; init; }

    /// <summary>
    /// World position Z in meters
    /// </summary>
    public float PositionZ { get; init; }

    #endregion // Properties
}