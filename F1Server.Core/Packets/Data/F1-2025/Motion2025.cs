using F1Server.Core.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2025
/// </summary>
public class Motion2025 : IMotion2025
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2025()
    {
        CarMotionData = new CarMotionData2025[ConstData.F12025MaxCars];

        for (var carIndex = 0; carIndex < CarMotionData.Length; ++carIndex)
        {
            CarMotionData[carIndex] = new CarMotionData2025();
        }
    }

    #endregion // Constructors

    #region IMotionBase

    /// <inheritdoc/>
    public ICarMotionDataBase[] CarMotionData { get; }

    #endregion // IMotionBase
}