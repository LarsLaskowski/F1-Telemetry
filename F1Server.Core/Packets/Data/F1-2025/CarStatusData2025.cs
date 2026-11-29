using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car status data - F1 2025. The layout is unchanged compared to F1 2024, so every property is
/// inherited from <see cref="CarStatusData2024"/>
/// </summary>
public class CarStatusData2025 : CarStatusData2024, ICarStatusData2025;