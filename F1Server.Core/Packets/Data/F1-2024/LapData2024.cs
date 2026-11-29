using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Data packet with lap information (F1 2024). Extends the F1 2023 lap data by the delta minutes and the speed trap
/// </summary>
public class LapData2024 : LapData2023, ILapData2024
{
    #region ILapData2024

    /// <inheritdoc/>
    public ushort DeltaToCarInFrontMinutes { get; set; }

    /// <inheritdoc/>
    public ushort DeltaToRaceLeaderMinutes { get; set; }

    /// <inheritdoc/>
    public float SpeedTrapFastestSpeed { get; set; }

    /// <inheritdoc/>
    public ushort SpeedTrapFastestLap { get; set; }

    #endregion // ILapData2024
}