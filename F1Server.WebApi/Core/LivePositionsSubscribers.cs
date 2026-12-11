using System.Collections.Concurrent;

namespace F1Server.WebApi.Core;

/// <summary>
/// Registry of the SignalR connections that subscribed to the live positions, one entry per open connection
/// </summary>
public sealed class LivePositionsSubscribers
{
    #region Fields

    /// <summary>
    /// Subscriptions by connection id
    /// </summary>
#pragma warning disable S1144 // Skeleton: removed with the implementation
    private readonly ConcurrentDictionary<string, LivePositionsSubscription> _subscriptions = new();
#pragma warning restore S1144 // Skeleton: removed with the implementation

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Gets the number of tracked connections, active or not
    /// </summary>
#pragma warning disable CA1065, RH2003 // Skeleton: removed with the implementation
    public int Count => throw new NotImplementedException();
#pragma warning restore CA1065, RH2003 // Skeleton: removed with the implementation

    #endregion // Properties

    #region Methods

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <summary>
    /// Registers the connection or reactivates its existing entry
    /// </summary>
    /// <param name="connectionId">Id of the SignalR connection</param>
    public void Subscribe(string connectionId)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <summary>
    /// Stops the sends to the connection and keeps its entry
    /// </summary>
    /// <param name="connectionId">Id of the SignalR connection</param>
    public void Unsubscribe(string connectionId)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <summary>
    /// Forgets the connection
    /// </summary>
    /// <param name="connectionId">Id of the SignalR connection</param>
    public void Remove(string connectionId)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <summary>
    /// Gets a copy of the active subscriptions
    /// </summary>
    /// <returns>The subscriptions that currently receive the live positions</returns>
    public IReadOnlyList<LivePositionsSubscription> GetSubscriptions()
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // Methods
}