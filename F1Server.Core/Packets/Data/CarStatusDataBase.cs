using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Base class of the car status data of a single car in all game versions, holds the properties which are equal in
/// all game versions
/// </summary>
public abstract class CarStatusDataBase : ICarStatusDataBase
{
    #region ICarStatusDataBase

    /// <inheritdoc/>
    public ushort TractionControl { get; set; }

    /// <inheritdoc/>
    public ushort AntiLockBrakes { get; set; }

    /// <inheritdoc/>
    public ushort FuelMix { get; set; }

    /// <inheritdoc/>
    public ushort FrontBrakeBias { get; set; }

    /// <inheritdoc/>
    public ushort PitLimiterStatus { get; set; }

    /// <inheritdoc/>
    public float FuelInTank { get; set; }

    /// <inheritdoc/>
    public float FuelCapacity { get; set; }

    /// <inheritdoc/>
    public float FuelRemainingLaps { get; set; }

    /// <inheritdoc/>
    public uint MaxRPM { get; set; }

    /// <inheritdoc/>
    public uint IdleRPM { get; set; }

    /// <inheritdoc/>
    public ushort MaxGears { get; set; }

    /// <inheritdoc/>
    public short DRSAllowed { get; set; }

    /// <inheritdoc/>
    public ushort ActualTyreCompound { get; set; }

    /// <inheritdoc/>
    public VisualTyreCompound VisualTyreCompound { get; set; }

    /// <inheritdoc/>
    public VehicleFiaFlagColor FiaFlags { get; set; }

    /// <inheritdoc/>
    public float ERSStoreEnergy { get; set; }

    /// <inheritdoc/>
    public ushort ERSDeployMode { get; set; }

    /// <inheritdoc/>
    public float ERSHarvestedThisLapMGUK { get; set; }

    /// <inheritdoc/>
    public float ERSHarvestedThisLapMGUH { get; set; }

    /// <inheritdoc/>
    public float ERSDeployedThisLap { get; set; }

    #endregion // ICarStatusDataBase
}