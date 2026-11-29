using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car status data - F1 2023. Extends the F1 2022 car status data by the engine power
/// </summary>
public class CarStatusData2023 : CarStatusData2022, ICarStatusData2023
{
    #region ICarStatusData2023

    /// <inheritdoc/>
    public float EnginePowerICE { get; set; }

    /// <inheritdoc/>
    public float EnginePowerMGUK { get; set; }

    #endregion // ICarStatusData2023
}