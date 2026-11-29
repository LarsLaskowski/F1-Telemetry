namespace F1Server.Data;

/// <summary>
/// Snapshot of the live positions of all cars of the live session, a new snapshot is created for every update
/// and is not changed afterwards, so it can be sent to the clients while the next packets are processed
/// </summary>
public class LivePositionsData
{
    #region Properties

    /// <summary>
    /// Database id of the session
    /// </summary>
    public long SessionDbId { get; init; }

    /// <summary>
    /// Database id of the track, 0 if the track is not known, used to load the learned track shape
    /// </summary>
    public long TrackDbId { get; init; }

    /// <summary>
    /// Database id of the game version, used to load the learned track shape
    /// </summary>
    public long GameVersionDbId { get; init; }

    /// <summary>
    /// Session time of the motion packet in seconds
    /// </summary>
    public float SessionTime { get; init; }

    /// <summary>
    /// Frame identifier of the motion packet
    /// </summary>
    public uint FrameIdentifier { get; init; }

    /// <summary>
    /// Positions of the cars
    /// </summary>
    public IReadOnlyList<LiveCarPositionData> Cars { get; init; } = [];

    #endregion // Properties
}