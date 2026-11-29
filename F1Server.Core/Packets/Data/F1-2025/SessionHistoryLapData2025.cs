using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Lap history data from session (F1 2025). The layout is unchanged compared to F1 2024, so every property is
/// inherited from <see cref="SessionHistoryLapData2024"/>
/// </summary>
public class SessionHistoryLapData2025 : SessionHistoryLapData2024, ILapHistoryData2025;