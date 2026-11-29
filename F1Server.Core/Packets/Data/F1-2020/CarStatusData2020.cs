using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car status data - F1 2020
/// </summary>
public class CarStatusData2020 : CarStatusDataBase, ICarStatusData2020
{
    #region ICarStatusData2020

    /// <inheritdoc/>
    public int DRSActivationDistance { get; set; }

    /// <inheritdoc/>
    public ushort TyresAgeLaps { get; set; }

    /// <inheritdoc/>
    public ushort[] TyreDamage { get; set; }

    /// <inheritdoc/>
    public ushort FrontLeftWingDamage { get; set; }

    /// <inheritdoc/>
    public ushort FrontRightWingDamage { get; set; }

    /// <inheritdoc/>
    public ushort RearWingDamage { get; set; }

    /// <inheritdoc/>
    public ushort EngineDamage { get; set; }

    /// <inheritdoc/>
    public ushort GearBoxDamage { get; set; }

    /// <inheritdoc/>
    public ushort DRSFault { get; set; }

    /// <inheritdoc/>
    public ushort[] TyresWear { get; set; }

    #endregion // ICarStatusData2020
}