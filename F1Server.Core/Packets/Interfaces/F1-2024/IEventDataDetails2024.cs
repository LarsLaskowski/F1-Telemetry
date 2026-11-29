using F1Server.Core.Enumerations;

namespace F1Server.Core.Packets.Interfaces;

/// <summary>
/// Interface for event details in the event data packet (F1 2024). Extends the F1 2023 event details by the safety
/// car and collision details
/// </summary>
public interface IEventDataDetails2024 : IEventDataDetails2023
{
    #region Properties

    /// <summary>
    /// Type of safety car
    /// </summary>
    SafetyCarStatus SafetyCarType { get; }

    /// <summary>
    /// Safety car event type
    /// </summary>
    SafetyCarEventType SafetyCarEvent { get; }

    /// <summary>
    /// Vehicle index of the first vehicle involved in the collision
    /// </summary>
    ushort CollisionVehicleIndex1 { get; }

    /// <summary>
    /// Vehicle index of the second vehicle involved in the collision
    /// </summary>
    ushort CollisionVehicleIndex2 { get; }

    #endregion // Properties
}