using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Data packet with lap information (F1 2019)
/// </summary>
public class LapData2019 : LapDataBase, ILapData2019
{
    #region LapDataBase

    /// <inheritdoc/>
    public override bool IsEmpty => CurrentLapNumber == 0 && CarPosition == 0 && GridPosition == 0 && TotalDistance <= 0.0;

    #endregion // LapDataBase

    #region ILapData2019

    /// <inheritdoc/>
    public float LastLapTime { get; set; }

    /// <inheritdoc/>
    public float CurrentLapTime { get; set; }

    /// <inheritdoc/>
    public float BestLapTime { get; set; }

    /// <inheritdoc/>
    public float Sector1Time { get; set; }

    /// <inheritdoc/>
    public float Sector2Time { get; set; }

    #endregion // ILapData2019
}