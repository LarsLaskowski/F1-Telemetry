using F1Server.Data;

namespace F1Server.WebApi.Core;

/// <summary>
/// State of the live positions subscription of one SignalR connection
/// </summary>
public sealed class LivePositionsSubscription
{
    #region Fields

    /// <summary>
    /// Whether the connection currently receives the live positions
    /// </summary>
    private volatile bool _isSubscribed;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LivePositionsSubscription"/> class
    /// </summary>
    /// <param name="connectionId">Id of the SignalR connection</param>
    public LivePositionsSubscription(string connectionId)
    {
        ConnectionId = connectionId;
        PendingSend = Task.CompletedTask;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Gets the id of the SignalR connection
    /// </summary>
    public string ConnectionId { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the connection currently receives the live positions
    /// </summary>
    public bool IsSubscribed
    {
        get => _isSubscribed;
        set => _isSubscribed = value;
    }

    /// <summary>
    /// Gets or sets the last snapshot sent to the connection
    /// </summary>
    public LivePositionsData? LastSnapshot { get; set; }

    /// <summary>
    /// Gets or sets the send to the connection that may still be pending
    /// </summary>
    public Task PendingSend { get; set; }

    #endregion // Properties
}