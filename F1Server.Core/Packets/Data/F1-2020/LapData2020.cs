using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Data packet with lap information (F1 2020)
/// </summary>
public class LapData2020 : LapDataBase, ILapData2020
{
    #region LapDataBase

    /// <inheritdoc/>
    public override bool IsEmpty => CurrentLapNumber == 0 && CarPosition == 0 && GridPosition == 0 && TotalDistance <= 0.0;

    #endregion // LapDataBase

    #region ILapData2020

    /// <inheritdoc/>
    public float LastLapTime { get; set; }

    /// <inheritdoc/>
    public float CurrentLapTime { get; set; }

    /// <inheritdoc/>
    public ushort Sector1Time { get; set; }

    /// <inheritdoc/>
    public ushort Sector2Time { get; set; }

    /// <inheritdoc/>
    public float BestLapTime { get; set; }

    /// <inheritdoc/>
    public ushort BestLapNumber { get; set; }

    /// <inheritdoc/>
    public ushort BestLapSector1Time { get; set; }

    /// <inheritdoc/>
    public ushort BestLapSector2Time { get; set; }

    /// <inheritdoc/>
    public ushort BestLapSector3Time { get; set; }

    /// <inheritdoc/>
    public ushort BestOverallSector1Time { get; set; }

    /// <inheritdoc/>
    public ushort BestOverallSector1LapNumber { get; set; }

    /// <inheritdoc/>
    public ushort BestOverallSector2Time { get; set; }

    /// <inheritdoc/>
    public ushort BestOverallSector2LapNumber { get; set; }

    /// <inheritdoc/>
    public ushort BestOverallSector3Time { get; set; }

    /// <inheritdoc/>
    public ushort BestOverallSector3LapNumber { get; set; }

    #endregion // ILapData2020
}