using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2024
/// </summary>
public class Motion2024 : IMotion2024
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2024()
    {
        CarMotionData = new CarMotionData2024[22];

        for (var carIndex = 0; carIndex < CarMotionData.Length; ++carIndex)
        {
            CarMotionData[carIndex] = new CarMotionData2024();
        }
    }

    #endregion // Constructors

    #region IMotionBase

    /// <inheritdoc/>
    public ICarMotionDataBase[] CarMotionData { get; }

    #endregion // IMotionBase
}