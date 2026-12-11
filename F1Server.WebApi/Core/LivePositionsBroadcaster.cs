using F1Server.Data;
using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.SignalR;

namespace F1Server.WebApi.Core;

/// <summary>
/// Sends the latest snapshot of the live positions every 100 milliseconds to each subscribed connection separately, with
/// at most one send pending per connection: a stalled connection skips snapshots and delays no other one. The packet
/// processing only replaces the snapshot, so a slow client never delays the processing and a snapshot is sent at most
/// once per connection. A cleared snapshot is sent once as <see langword="null"/>
/// </summary>
public sealed class LivePositionsBroadcaster : BackgroundService
{
    #region Constants

    /// <summary>
    /// Name of the client method receiving the live positions
    /// </summary>
    public const string LivePositionsMethod = "LivePositionsUpdated";

    /// <summary>
    /// Interval in milliseconds between two checks for a new snapshot
    /// </summary>
    private const int BroadcastInterval = 100;

    #endregion // Constants

    #region Fields

#pragma warning disable S4487 // Skeleton: removed with the implementation
    /// <summary>
    /// Application data holding the latest snapshot
    /// </summary>
    private readonly F1ServerApplicationData _appData;
#pragma warning restore S4487 // Skeleton: removed with the implementation

#pragma warning disable S4487 // Skeleton: removed with the implementation
    /// <summary>
    /// Live session SignalR hub
    /// </summary>
    private readonly IHubContext<LiveSessionHub> _hub;
#pragma warning restore S4487 // Skeleton: removed with the implementation

#pragma warning disable S4487 // Skeleton: removed with the implementation
    /// <summary>
    /// Logging interface
    /// </summary>
    private readonly ILogger<LivePositionsBroadcaster> _logger;
#pragma warning restore S4487 // Skeleton: removed with the implementation

#pragma warning disable S4487 // Skeleton: removed with the implementation
    /// <summary>
    /// Registry of the subscribed connections
    /// </summary>
    private readonly LivePositionsSubscribers _subscribers;
#pragma warning restore S4487 // Skeleton: removed with the implementation

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="appData">Application data</param>
    /// <param name="subscribers">Registry of the subscribed connections</param>
    /// <param name="hub">Live session SignalR hub</param>
    /// <param name="logger">Logging interface</param>
    public LivePositionsBroadcaster(F1ServerApplicationData appData, LivePositionsSubscribers subscribers, IHubContext<LiveSessionHub> hub, ILogger<LivePositionsBroadcaster> logger)
    {
        _appData = appData;
        _subscribers = subscribers;
        _hub = hub;
        _logger = logger;
    }

    #endregion // Constructors

    #region Methods

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <summary>
    /// Starts the send of the latest snapshot to every subscribed connection that has not received it and has no send
    /// pending, without waiting for the sends; a snapshot cleared since the last send is sent as <see langword="null"/> once
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns><see langword="true"/> if at least one send was started</returns>
    internal bool Broadcast(CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // Methods

    #region BackgroundService

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using (var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(BroadcastInterval)))
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                Broadcast(stoppingToken);
            }
        }
    }

    #endregion // BackgroundService
}