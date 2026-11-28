using F1Server.Core.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2025
/// </summary>
public class Motion2025 : Motion2024, IMotion2025
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2025()
        : base(ConstData.F12025MaxCars, () => new CarMotionData2025())
    {
    }

    /// <summary>
    /// Constructor for the motion data of later game versions, which reuse this layout
    /// </summary>
    /// <param name="carCount">Number of cars of the game version</param>
    /// <param name="createCarMotionData">Creates the motion data of a single car of the game version</param>
    protected Motion2025(int carCount, Func<ICarMotionDataBase> createCarMotionData)
        : base(carCount, createCarMotionData)
    {
    }

    #endregion // Constructors
}