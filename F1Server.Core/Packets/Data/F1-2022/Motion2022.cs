using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Motion data - F1 2022
/// </summary>
public class Motion2022 : Motion2021, IMotion2022
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public Motion2022()
        : base(22, () => new CarMotionData2022())
    {
    }

    #endregion // Constructors
}