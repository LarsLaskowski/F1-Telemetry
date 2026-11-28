using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation motion data of a single car - F1 2023
/// </summary>
public class CarMotionData2023 : CarMotionData2022, ICarMotionData2023;