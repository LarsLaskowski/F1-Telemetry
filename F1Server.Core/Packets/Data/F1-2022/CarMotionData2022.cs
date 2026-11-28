using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation motion data of a single car - F1 2022
/// </summary>
public class CarMotionData2022 : CarMotionData2021, ICarMotionData2022;