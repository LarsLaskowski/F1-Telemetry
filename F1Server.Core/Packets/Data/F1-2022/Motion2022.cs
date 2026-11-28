using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2022
/// </summary>
public class Motion2022 : IMotion2022
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2022()
    {
        CarMotionData = new CarMotionData2022[22];

        for (var carIndex = 0; carIndex < CarMotionData.Length; ++carIndex)
        {
            CarMotionData[carIndex] = new CarMotionData2022();
        }
    }

    #endregion // Constructors

    #region IMotionBase

    /// <inheritdoc/>
    public ICarMotionDataBase[] CarMotionData { get; }

    #endregion // IMotionBase

    #region IMotion2021

    /// <inheritdoc/>
    public WheelValues SuspensionPosition { get; } = new();

    /// <inheritdoc/>
    public WheelValues SuspensionVelocity { get; } = new();

    /// <inheritdoc/>
    public WheelValues SuspensionAcceleration { get; } = new();

    /// <inheritdoc/>
    public WheelValues WheelSpeed { get; } = new();

    /// <inheritdoc/>
    public WheelValues WheelSlip { get; } = new();

    /// <inheritdoc/>
    public float LocalVelocityX { get; set; }

    /// <inheritdoc/>
    public float LocalVelocityY { get; set; }

    /// <inheritdoc/>
    public float LocalVelocityZ { get; set; }

    /// <inheritdoc/>
    public float AngularVelocityX { get; set; }

    /// <inheritdoc/>
    public float AngularVelocityY { get; set; }

    /// <inheritdoc/>
    public float AngularVelocityZ { get; set; }

    /// <inheritdoc/>
    public float AngularAccelerationX { get; set; }

    /// <inheritdoc/>
    public float AngularAccelerationY { get; set; }

    /// <inheritdoc/>
    public float AngularAccelerationZ { get; set; }

    /// <inheritdoc/>
    public float FrontWheelsAngle { get; set; }

    #endregion // IMotion2021
}