using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2021
/// </summary>
public class Motion2021 : MotionBase, IMotion2021
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2021()
        : base(22, () => new CarMotionData2021())
    {
    }

    /// <summary>
    /// Constructor for the motion data of later game versions, which reuse this layout
    /// </summary>
    /// <param name="carCount">Number of cars of the game version</param>
    /// <param name="createCarMotionData">Creates the motion data of a single car of the game version</param>
    protected Motion2021(int carCount, Func<ICarMotionDataBase> createCarMotionData)
        : base(carCount, createCarMotionData)
    {
    }

    #endregion // Constructors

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