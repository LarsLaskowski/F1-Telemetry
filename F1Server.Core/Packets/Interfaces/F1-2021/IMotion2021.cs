using F1Server.Core.Packets.Data;

namespace F1Server.Core.Packets.Interfaces;

/// <summary>
/// Motion data - F1 2021, contains additional data of the player car
/// </summary>
public interface IMotion2021 : IMotionBase
{
    #region Properties

    /// <summary>
    /// Suspension position of each wheel
    /// </summary>
    WheelValues SuspensionPosition { get; }

    /// <summary>
    /// Suspension velocity of each wheel
    /// </summary>
    WheelValues SuspensionVelocity { get; }

    /// <summary>
    /// Suspension acceleration of each wheel
    /// </summary>
    WheelValues SuspensionAcceleration { get; }

    /// <summary>
    /// Speed of each wheel
    /// </summary>
    WheelValues WheelSpeed { get; }

    /// <summary>
    /// Slip ratio of each wheel
    /// </summary>
    WheelValues WheelSlip { get; }

    /// <summary>
    /// Velocity in local space X
    /// </summary>
    float LocalVelocityX { get; set; }

    /// <summary>
    /// Velocity in local space Y
    /// </summary>
    float LocalVelocityY { get; set; }

    /// <summary>
    /// Velocity in local space Z
    /// </summary>
    float LocalVelocityZ { get; set; }

    /// <summary>
    /// Angular velocity X component
    /// </summary>
    float AngularVelocityX { get; set; }

    /// <summary>
    /// Angular velocity Y component
    /// </summary>
    float AngularVelocityY { get; set; }

    /// <summary>
    /// Angular velocity Z component
    /// </summary>
    float AngularVelocityZ { get; set; }

    /// <summary>
    /// Angular acceleration X component
    /// </summary>
    float AngularAccelerationX { get; set; }

    /// <summary>
    /// Angular acceleration Y component
    /// </summary>
    float AngularAccelerationY { get; set; }

    /// <summary>
    /// Angular acceleration Z component
    /// </summary>
    float AngularAccelerationZ { get; set; }

    /// <summary>
    /// Current front wheels angle in radians
    /// </summary>
    float FrontWheelsAngle { get; set; }

    #endregion // Properties
}