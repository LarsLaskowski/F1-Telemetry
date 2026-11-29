using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Lap history data from session (F1 2024). The layout is unchanged compared to F1 2023, so every property is
/// inherited from <see cref="SessionHistoryLapData2023"/>
/// </summary>
public class SessionHistoryLapData2024 : SessionHistoryLapData2023, ILapHistoryData2024;