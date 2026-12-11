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

#pragma warning disable S4487 // Skeleton: removed with the implementation
    /// <summary>
    /// Application data holding the current live session snapshot
    /// </summary>
    private readonly F1ServerApplicationData _appData;
#pragma warning restore S4487 // Skeleton: removed with the implementation

#pragma warning disable S4487 // Skeleton: removed with the implementation
    /// <summary>
    /// Registry of the connections subscribed to the live positions
    /// </summary>
    private readonly LivePositionsSubscribers _subscribers;
#pragma warning restore S4487 // Skeleton: removed with the implementation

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
#pragma warning disable RH2003 // Skeleton: removed with the implementation
    public Task SubscribeLivePositionsAsync()
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    /// <summary>
    /// Unsubscribes the calling client from the live positions of the cars and keeps its entry
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation</returns>
    [HubMethodName("UnsubscribeLivePositions")]
#pragma warning disable RH2003 // Skeleton: removed with the implementation
    public Task UnsubscribeLivePositionsAsync()
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // Methods

    #region Hub

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <inheritdoc/>
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // Hub
}