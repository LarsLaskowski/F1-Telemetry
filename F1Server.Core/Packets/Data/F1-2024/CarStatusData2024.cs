using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car status data - F1 2024. The layout is unchanged compared to F1 2023, so every property is
/// inherited from <see cref="CarStatusData2023"/>
/// </summary>
public class CarStatusData2024 : CarStatusData2023, ICarStatusData2024;