using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation motion data of a single car - F1 2021
/// </summary>
public class CarMotionData2021 : ICarMotionData2021
{
    #region ICarMotionDataBase

    /// <inheritdoc/>
    public float WorldPositionX { get; set; }

    /// <inheritdoc/>
    public float WorldPositionY { get; set; }

    /// <inheritdoc/>
    public float WorldPositionZ { get; set; }

    /// <inheritdoc/>
    public float WorldVelocityX { get; set; }

    /// <inheritdoc/>
    public float WorldVelocityY { get; set; }

    /// <inheritdoc/>
    public float WorldVelocityZ { get; set; }

    /// <inheritdoc/>
    public float WorldForwardDirX { get; set; }

    /// <inheritdoc/>
    public float WorldForwardDirY { get; set; }

    /// <inheritdoc/>
    public float WorldForwardDirZ { get; set; }

    /// <inheritdoc/>
    public float WorldRightDirX { get; set; }

    /// <inheritdoc/>
    public float WorldRightDirY { get; set; }

    /// <inheritdoc/>
    public float WorldRightDirZ { get; set; }

    /// <inheritdoc/>
    public float GForceLateral { get; set; }

    /// <inheritdoc/>
    public float GForceLongitudinal { get; set; }

    /// <inheritdoc/>
    public float GForceVertical { get; set; }

    /// <inheritdoc/>
    public float Yaw { get; set; }

    /// <inheritdoc/>
    public float Pitch { get; set; }

    /// <inheritdoc/>
    public float Roll { get; set; }

    #endregion // ICarMotionDataBase
}