using F1Server.Core.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2026
/// </summary>
public class Motion2026 : IMotion2026
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2026()
    {
        CarMotionData = new CarMotionData2026[ConstData.F12026MaxCars];

        for (var carIndex = 0; carIndex < CarMotionData.Length; ++carIndex)
        {
            CarMotionData[carIndex] = new CarMotionData2026();
        }
    }

    #endregion // Constructors

    #region IMotionBase

    /// <inheritdoc/>
    public ICarMotionDataBase[] CarMotionData { get; }

    #endregion // IMotionBase
}