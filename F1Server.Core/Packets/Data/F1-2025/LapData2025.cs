using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Data packet with lap information (F1 2025). The layout is unchanged compared to F1 2024, so every property is
/// inherited from <see cref="LapData2024"/>
/// </summary>
public class LapData2025 : LapData2024, ILapData2025;