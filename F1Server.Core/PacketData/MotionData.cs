using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.PacketData;

/// <summary>
/// Motion data of all cars
/// </summary>
public class MotionData : PacketDataBase<IMotionBase>
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="packetHeader">Header of packet</param>
    /// <param name="motionData">Motion data</param>
    public MotionData(PacketHeader packetHeader, IMotionBase motionData)
        : base(packetHeader, motionData)
    {
    }

    #endregion // Constructors
}