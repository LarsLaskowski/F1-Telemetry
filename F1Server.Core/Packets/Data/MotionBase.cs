using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Base class of the motion data of all game versions, holds the motion data of all cars
/// </summary>
public abstract class MotionBase : IMotionBase
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="carCount">Number of cars of the game version</param>
    /// <param name="createCarMotionData">Creates the motion data of a single car of the game version</param>
    protected MotionBase(int carCount, Func<ICarMotionDataBase> createCarMotionData)
    {
        CarMotionData = new ICarMotionDataBase[carCount];

        for (var carIndex = 0; carIndex < CarMotionData.Length; ++carIndex)
        {
            CarMotionData[carIndex] = createCarMotionData();
        }
    }

    #endregion // Constructors

    #region IMotionBase

    /// <inheritdoc/>
    public ICarMotionDataBase[] CarMotionData { get; }

    #endregion // IMotionBase
}