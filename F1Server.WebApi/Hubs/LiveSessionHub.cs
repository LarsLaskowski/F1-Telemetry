using Microsoft.AspNetCore.SignalR;

namespace F1Server.WebApi.Hubs;

/// <summary>
/// SignalR-Hub for live sessions. The live positions of the cars are sent about 10 times per second, so only the
/// clients that subscribed to them receive them
/// </summary>
public class LiveSessionHub : Hub
{
    #region Constants

    /// <summary>
    /// Name of the group of the clients receiving the live positions
    /// </summary>
    public const string LivePositionsGroup = "LivePositions";

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Subscribes the calling client to the live positions of the cars
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation</returns>
    [HubMethodName("SubscribeLivePositions")]
    public Task SubscribeLivePositionsAsync()
    {
        return Groups.AddToGroupAsync(Context.ConnectionId, LivePositionsGroup);
    }

    /// <summary>
    /// Unsubscribes the calling client from the live positions of the cars
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation</returns>
    [HubMethodName("UnsubscribeLivePositions")]
    public Task UnsubscribeLivePositionsAsync()
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, LivePositionsGroup);
    }

    #endregion // Methods
}