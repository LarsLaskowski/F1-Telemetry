using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car status data - F1 2022. The layout is unchanged compared to F1 2021, so every property is
/// inherited from <see cref="CarStatusData2021"/>
/// </summary>
public class CarStatusData2022 : CarStatusData2021, ICarStatusData2022;