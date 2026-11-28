using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2023
/// </summary>
public class Motion2023 : MotionBase, IMotion2023
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2023()
        : base(22, () => new CarMotionData2023())
    {
    }

    /// <summary>
    /// Constructor for the motion data of later game versions, which reuse this layout
    /// </summary>
    /// <param name="carCount">Number of cars of the game version</param>
    /// <param name="createCarMotionData">Creates the motion data of a single car of the game version</param>
    protected Motion2023(int carCount, Func<ICarMotionDataBase> createCarMotionData)
        : base(carCount, createCarMotionData)
    {
    }

    #endregion // Constructors
}