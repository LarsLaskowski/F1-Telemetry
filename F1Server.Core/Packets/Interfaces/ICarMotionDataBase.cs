namespace F1Server.Core.Packets.Interfaces;

/// <summary>
/// Motion data of a single car across all F1 game versions
/// </summary>
public interface ICarMotionDataBase
{
    #region Properties

    /// <summary>
    /// World space X position in metres
    /// </summary>
    float WorldPositionX { get; set; }

    /// <summary>
    /// World space Y position in metres
    /// </summary>
    float WorldPositionY { get; set; }

    /// <summary>
    /// World space Z position in metres
    /// </summary>
    float WorldPositionZ { get; set; }

    /// <summary>
    /// Velocity in world space X in metres per second
    /// </summary>
    float WorldVelocityX { get; set; }

    /// <summary>
    /// Velocity in world space Y in metres per second
    /// </summary>
    float WorldVelocityY { get; set; }

    /// <summary>
    /// Velocity in world space Z in metres per second
    /// </summary>
    float WorldVelocityZ { get; set; }

    /// <summary>
    /// World space forward X direction, normalised to -1.0 - 1.0
    /// </summary>
    float WorldForwardDirX { get; set; }

    /// <summary>
    /// World space forward Y direction, normalised to -1.0 - 1.0
    /// </summary>
    float WorldForwardDirY { get; set; }

    /// <summary>
    /// World space forward Z direction, normalised to -1.0 - 1.0
    /// </summary>
    float WorldForwardDirZ { get; set; }

    /// <summary>
    /// World space right X direction, normalised to -1.0 - 1.0
    /// </summary>
    float WorldRightDirX { get; set; }

    /// <summary>
    /// World space right Y direction, normalised to -1.0 - 1.0
    /// </summary>
    float WorldRightDirY { get; set; }

    /// <summary>
    /// World space right Z direction, normalised to -1.0 - 1.0
    /// </summary>
    float WorldRightDirZ { get; set; }

    /// <summary>
    /// Lateral G-force component
    /// </summary>
    float GForceLateral { get; set; }

    /// <summary>
    /// Longitudinal G-force component
    /// </summary>
    float GForceLongitudinal { get; set; }

    /// <summary>
    /// Vertical G-force component
    /// </summary>
    float GForceVertical { get; set; }

    /// <summary>
    /// Yaw angle in radians
    /// </summary>
    float Yaw { get; set; }

    /// <summary>
    /// Pitch angle in radians
    /// </summary>
    float Pitch { get; set; }

    /// <summary>
    /// Roll angle in radians
    /// </summary>
    float Roll { get; set; }

    #endregion // Properties
}