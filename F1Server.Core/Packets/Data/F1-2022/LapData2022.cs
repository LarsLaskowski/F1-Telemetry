using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Data packet with lap information (F1 2022). The layout is unchanged compared to F1 2021, so every property is
/// inherited from <see cref="LapData2021"/>
/// </summary>
public class LapData2022 : LapData2021, ILapData2022;