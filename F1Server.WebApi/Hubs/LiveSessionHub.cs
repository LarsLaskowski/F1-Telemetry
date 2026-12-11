using F1Server.Data;
using F1Server.WebApi.Core;

using Microsoft.AspNetCore.SignalR;

namespace F1Server.WebApi.Hubs;

/// <summary>
/// SignalR-Hub for live sessions. The live positions of the cars are sent about 10 times per second, so only the
/// connections registered as subscribers receive them, each one separately; a subscriber also gets the current
/// positions at once and is forgotten when its connection closes
/// </summary>
public class LiveSessionHub : Hub
{
    #region Fields

    /// <summary>
    /// Application data holding the current live session snapshot
    /// </summary>
    private readonly F1ServerApplicationData _appData;

    /// <summary>
    /// Registry of the connections subscribed to the live positions
    /// </summary>
    private readonly LivePositionsSubscribers _subscribers;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveSessionHub"/> class
    /// </summary>
    /// <param name="appData">Application data holding the current live session snapshot</param>
    /// <param name="subscribers">Registry of the connections subscribed to the live positions</param>
    public LiveSessionHub(F1ServerApplicationData appData, LivePositionsSubscribers subscribers)
    {
        _appData = appData;
        _subscribers = subscribers;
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
        _subscribers.Subscribe(Context.ConnectionId);

        if (Context.ConnectionAborted.IsCancellationRequested)
        {
            // The disconnect handler may already have run, so the entry just added would never be removed
            _subscribers.Remove(Context.ConnectionId);

            return;
        }

        var snapshot = _appData.LivePositions;

        if (snapshot is not null)
        {
            await Clients.Caller.SendAsync(LivePositionsBroadcaster.LivePositionsMethod, snapshot).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Unsubscribes the calling client from the live positions of the cars and keeps its entry
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation</returns>
    [HubMethodName("UnsubscribeLivePositions")]
    public Task UnsubscribeLivePositionsAsync()
    {
        _subscribers.Unsubscribe(Context.ConnectionId);

        return Task.CompletedTask;
    }

    #endregion // Methods

    #region Hub

    /// <inheritdoc/>
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _subscribers.Remove(Context.ConnectionId);

        return base.OnDisconnectedAsync(exception);
    }

    #endregion // Hub
}