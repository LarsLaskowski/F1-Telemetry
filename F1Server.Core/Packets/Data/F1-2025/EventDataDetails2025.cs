using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Event details of event in F1 2025. Extends the F1 2024 event details by the retirement reason, the stop-and-go
/// penalty time and the reason why DRS is disabled
/// </summary>
internal class EventDataDetails2025 : EventDataDetails2024, IEventDataDetails2025
{
    #region IEventDataDetails2025

    /// <inheritdoc/>
    public ResultReason RetirementReason { get; set; }

    /// <inheritdoc/>
    public float StopAndGoPenaltyTime { get; set; }

    /// <inheritdoc/>
    public DrsDisabledReason DrsDisabledReason { get; set; }

    #endregion // IEventDataDetails2025
}