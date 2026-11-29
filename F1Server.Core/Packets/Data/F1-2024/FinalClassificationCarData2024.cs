using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Final classification data - F1 2024. The layout is unchanged compared to F1 2023, so every property is inherited
/// from <see cref="FinalClassificationCarData2023"/>
/// </summary>
public class FinalClassificationCarData2024 : FinalClassificationCarData2023, IFinalClassification2024;