namespace F1Server.Core.Packets.Interfaces;

/// <summary>
/// Motion data of all cars across all F1 game versions
/// </summary>
public interface IMotionBase
{
    #region Properties

    /// <summary>
    /// Motion data of all cars, indexed by the car index of the packet
    /// </summary>
    ICarMotionDataBase[] CarMotionData { get; }

    #endregion // Properties
}