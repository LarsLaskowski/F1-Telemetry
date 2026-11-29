using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Data packet with lap information (F1 2021)
/// </summary>
public class LapData2021 : LapDataBase, ILapData2021
{
    #region LapDataBase

    /// <inheritdoc/>
    public override bool IsEmpty => GridPosition == 0 && CurrentLapTime == 0;

    #endregion // LapDataBase

    #region ILapData2021

    /// <inheritdoc/>
    public uint LastLapTime { get; set; }

    /// <inheritdoc/>
    public uint CurrentLapTime { get; set; }

    /// <inheritdoc/>
    public ushort Sector1Time { get; set; }

    /// <inheritdoc/>
    public ushort Sector2Time { get; set; }

    /// <inheritdoc/>
    public ushort Warnings { get; set; }

    /// <inheritdoc/>
    public ushort NumberUnservedDriveThroughPens { get; set; }

    /// <inheritdoc/>
    public ushort NumberUnservedStopAndGoPenalties { get; set; }

    /// <inheritdoc/>
    public ushort NumberPitStops { get; set; }

    /// <inheritdoc/>
    public bool IsPitLaneTimerActive { get; set; }

    /// <inheritdoc/>
    public ushort PitLaneTimeInLane { get; set; }

    /// <inheritdoc/>
    public ushort PitStopTimer { get; set; }

    /// <inheritdoc/>
    public bool PitStopShouldServePenalty { get; set; }

    #endregion // ILapData2021
}