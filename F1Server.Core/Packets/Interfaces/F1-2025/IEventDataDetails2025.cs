using F1Server.Core.Enumerations;

namespace F1Server.Core.Packets.Interfaces;

/// <summary>
/// Interface for event details in the event data packet (F1 2025). Extends the F1 2024 event details by the
/// retirement reason, the stop-and-go penalty time and the reason why DRS is disabled
/// </summary>
public interface IEventDataDetails2025 : IEventDataDetails2024
{
    #region Properties

    /// <summary>
    /// Reason of retirement
    /// </summary>
    ResultReason RetirementReason { get; }

    /// <summary>
    /// Duration of the stop-and-go penalty in seconds
    /// </summary>
    float StopAndGoPenaltyTime { get; }

    /// <summary>
    /// Reason why DRS is disabled
    /// </summary>
    DrsDisabledReason DrsDisabledReason { get; }

    #endregion // Properties
}