using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Final classification data - F1 2025. Extends the F1 2024 data by the result reason
/// </summary>
public class FinalClassificationCarData2025 : FinalClassificationCarData2024, IFinalClassification2025
{
    #region IFinalClassification2025

    /// <inheritdoc/>
    public ResultReason ResultReason { get; set; }

    #endregion // IFinalClassification2025
}