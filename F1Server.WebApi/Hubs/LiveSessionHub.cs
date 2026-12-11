using F1Server.Data;
using F1Server.WebApi.Core;

using Microsoft.AspNetCore.SignalR;

namespace F1Server.WebApi.Hubs;

/// <summary>
/// SignalR-Hub for live sessions. The live positions of the cars are sent about 10 times per second, so only the
/// clients that subscribed to them receive them; a subscriber also gets the current positions at once
/// </summary>
public class LiveSessionHub : Hub
{
    #region Constants

    /// <summary>
    /// Name of the group of the clients receiving the live positions
    /// </summary>
    public const string LivePositionsGroup = "LivePositions";

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Application data holding the current live session snapshot
    /// </summary>
    private readonly F1ServerApplicationData _appData;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSessionHub"/> class
    /// </summary>
    /// <param name="appData">Application data holding the current live session snapshot</param>
    public LiveSessionHub(F1ServerApplicationData appData)
    {
        _appData = appData;
    }

    #endregion // Constructors

    #region Methods

    /// <summary>
    /// Subscribes the calling client to the live positions of the cars and sends it the current snapshot, if there is one
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation</returns>
    [HubMethodName("SubscribeLivePositions")]
    public async Task SubscribeLivePositionsAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, LivePositionsGroup).ConfigureAwait(false);

        var snapshot = _appData.LivePositions;

        if (snapshot is not null)
        {
            await Clients.Caller.SendAsync(LivePositionsBroadcaster.LivePositionsMethod, snapshot).ConfigureAwait(false);
        }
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