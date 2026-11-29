using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Final classification data - F1 2023. The layout is unchanged compared to F1 2022, so every property is inherited
/// from <see cref="FinalClassificationCarData2022"/>
/// </summary>
public class FinalClassificationCarData2023 : FinalClassificationCarData2022, IFinalClassification2023;