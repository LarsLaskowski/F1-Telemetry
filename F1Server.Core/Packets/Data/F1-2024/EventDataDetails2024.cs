using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Event details of event in F1 2024. Extends the F1 2023 event details by the safety car and collision details
/// </summary>
internal class EventDataDetails2024 : EventDataDetails2023, IEventDataDetails2024
{
    #region IEventDataDetails2024

    /// <inheritdoc/>
    public SafetyCarStatus SafetyCarType { get; set; }

    /// <inheritdoc/>
    public SafetyCarEventType SafetyCarEvent { get; set; }

    /// <inheritdoc/>
    public ushort CollisionVehicleIndex1 { get; set; }

    /// <inheritdoc/>
    public ushort CollisionVehicleIndex2 { get; set; }

    #endregion // IEventDataDetails2024
}