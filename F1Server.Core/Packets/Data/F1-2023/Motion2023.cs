using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2023
/// </summary>
public class Motion2023 : IMotion2023
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2023()
    {
        CarMotionData = new CarMotionData2023[22];

        for (var carIndex = 0; carIndex < CarMotionData.Length; ++carIndex)
        {
            CarMotionData[carIndex] = new CarMotionData2023();
        }
    }

    #endregion // Constructors

    #region IMotionBase

    /// <inheritdoc/>
    public ICarMotionDataBase[] CarMotionData { get; }

    #endregion // IMotionBase
}