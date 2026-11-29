using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Event details of event in F1 2023. Extends the F1 2022 event details by the overtake and red flag details
/// </summary>
internal class EventDataDetails2023 : EventDataDetails2022, IEventDataDetails2023
{
    #region IEventDataDetails2023

    /// <inheritdoc/>
    public ushort OvertakingVehicleIndex { get; set; }

    /// <inheritdoc/>
    public ushort BeingOvertakenVehicleIndex { get; set; }

    /// <inheritdoc/>
    public bool IsRedFlag { get; set; }

    #endregion // IEventDataDetails2023
}