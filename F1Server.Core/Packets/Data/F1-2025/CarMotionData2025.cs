using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation motion data of a single car - F1 2025
/// </summary>
public class CarMotionData2025 : CarMotionData2024, ICarMotionData2025;