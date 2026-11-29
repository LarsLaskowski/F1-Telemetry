using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Base class of the lap data of a single car in all game versions, holds the properties which are equal in all game
/// versions
/// </summary>
public abstract class LapDataBase : ILapDataBase
{
    #region ILapDataBase

    /// <inheritdoc/>
    public abstract bool IsEmpty { get; }

    /// <inheritdoc/>
    public float LapDistance { get; set; }

    /// <inheritdoc/>
    public float TotalDistance { get; set; }

    /// <inheritdoc/>
    public float SafetyCarDelta { get; set; }

    /// <inheritdoc/>
    public ushort CarPosition { get; set; }

    /// <inheritdoc/>
    public ushort CurrentLapNumber { get; set; }

    /// <inheritdoc/>
    public PitStatus CurrentPitStatus { get; set; }

    /// <inheritdoc/>
    public Sector CurrentSector { get; set; }

    /// <inheritdoc/>
    public bool IsCurrentLapInvalid { get; set; }

    /// <inheritdoc/>
    public ushort TimePenalties { get; set; }

    /// <inheritdoc/>
    public ushort GridPosition { get; set; }

    /// <inheritdoc/>
    public DriverStatus CurrentDriverStatus { get; set; }

    /// <inheritdoc/>
    public ResultStatus CurrentResultStatus { get; set; }

    #endregion // ILapDataBase
}