namespace F1Server.Core.Packets.Interfaces;

/// <summary>
/// Interface for event details in the event data packet (F1 2023). Extends the F1 2022 event details by the overtake
/// and red flag details
/// </summary>
public interface IEventDataDetails2023 : IEventDataDetails2022
{
    #region Properties

    /// <summary>
    /// Vehicle index of the vehicle overtaking
    /// </summary>
    ushort OvertakingVehicleIndex { get; }

    /// <summary>
    /// Vehicle index of vehicle being overtaken
    /// </summary>
    ushort BeingOvertakenVehicleIndex { get; }

    /// <summary>
    /// Red flag shown
    /// </summary>
    bool IsRedFlag { get; }

    #endregion // Properties
}