using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Data packet with lap information (F1 2023). Extends the F1 2022 lap data by the sector minutes, the deltas and
/// the corner cutting warnings
/// </summary>
public class LapData2023 : LapData2022, ILapData2023
{
    #region ILapData2023

    /// <inheritdoc/>
    public ushort Sector1TimeMinutes { get; set; }

    /// <inheritdoc/>
    public ushort Sector2TimeMinutes { get; set; }

    /// <inheritdoc/>
    public ushort DeltaToCarInFront { get; set; }

    /// <inheritdoc/>
    public ushort DeltaToRaceLeader { get; set; }

    /// <inheritdoc/>
    public ushort CornerCuttingWarnings { get; set; }

    #endregion // ILapData2023
}