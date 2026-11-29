using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car status data - F1 2019
/// </summary>
public class CarStatusData2019 : CarStatusDataBase, ICarStatusData2019
{
    #region ICarStatusData2019

    /// <inheritdoc/>
    public ushort[] TyresWear { get; set; }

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

    #endregion // ICarStatusData2019
}