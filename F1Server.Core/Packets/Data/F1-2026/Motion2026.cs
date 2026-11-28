using F1Server.Core.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2026
/// </summary>
public class Motion2026 : Motion2025, IMotion2026
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2026()
        : base(ConstData.F12026MaxCars, () => new CarMotionData2026())
    {
    }

    #endregion // Constructors
}