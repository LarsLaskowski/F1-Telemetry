using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Time trial data (F1 2025). The layout is unchanged compared to F1 2024, so every property is inherited from
/// <see cref="TimeTrialDataSet2024"/>
/// </summary>
public class TimeTrialDataSet2025 : TimeTrialDataSet2024, ITimeTrialDataSet2025;