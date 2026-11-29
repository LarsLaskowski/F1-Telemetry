using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car status data - F1 2021
/// </summary>
public class CarStatusData2021 : CarStatusDataBase, ICarStatusData2021
{
    #region ICarStatusData2021

    /// <inheritdoc/>
    public int DRSActivationDistance { get; set; }

    /// <inheritdoc/>
    public ushort TyresAgeLaps { get; set; }

    /// <inheritdoc/>
    public ushort NetworkPaused { get; set; }

    #endregion // ICarStatusData2021
}