using F1Server.Data;
using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.SignalR;

namespace F1Server.WebApi.Core;

/// <summary>
/// Sends the latest snapshot of the live positions every 100 milliseconds to the clients subscribed to
/// <see cref="LiveSessionHub.LivePositionsGroup"/>. The packet processing only replaces the snapshot, so a slow client
/// never delays the processing and a snapshot is sent at most once. A cleared snapshot is sent once as <see langword="null"/>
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

    /// <summary>
    /// Application data holding the latest snapshot
    /// </summary>
    private readonly F1ServerApplicationData _appData;

    /// <summary>
    /// Live session SignalR hub
    /// </summary>
    private readonly IHubContext<LiveSessionHub> _hub;

    /// <summary>
    /// Logging interface
    /// </summary>
    private readonly ILogger<LivePositionsBroadcaster> _logger;

    /// <summary>
    /// Last sent snapshot
    /// </summary>
    private LivePositionsData? _lastSnapshot;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="appData">Application data</param>
    /// <param name="hub">Live session SignalR hub</param>
    /// <param name="logger">Logging interface</param>
    public LivePositionsBroadcaster(F1ServerApplicationData appData, IHubContext<LiveSessionHub> hub, ILogger<LivePositionsBroadcaster> logger)
    {
        _appData = appData;
        _hub = hub;
        _logger = logger;
    }

    #endregion // Constructors

    #region Methods

    /// <summary>
    /// Sends the latest snapshot if it was not sent yet, a snapshot cleared since the last send is sent as
    /// <see langword="null"/> once
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns><see langword="true"/> if a snapshot or the clearing of it was sent</returns>
    internal async Task<bool> BroadcastAsync(CancellationToken cancellationToken)
    {
        var snapshot = _appData.LivePositions;

        if (ReferenceEquals(snapshot, _lastSnapshot))
        {
            return false;
        }

        _lastSnapshot = snapshot;

        await _hub.Clients.Group(LiveSessionHub.LivePositionsGroup)
                          .SendAsync(LivePositionsMethod, snapshot, cancellationToken)
                          .ConfigureAwait(false);

        return true;
    }

    #endregion // Methods

    #region BackgroundService

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using (var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(BroadcastInterval)))
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await BroadcastAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A failing broadcast must not end the loop, the next snapshot is sent with the next tick
                    _logger.LivePositionsBroadcastFailed(ex);
                }
            }
        }
    }

    #endregion // BackgroundService
}