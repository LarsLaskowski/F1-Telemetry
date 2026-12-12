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
    private readonly ConcurrentDictionary<string, LivePositionsSubscription> _subscriptions = new();

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Gets the number of tracked connections, active or not
    /// </summary>
    public int Count => _subscriptions.Count;

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Registers the connection or reactivates its existing entry
    /// </summary>
    /// <param name="connectionId">Id of the SignalR connection</param>
    public void Subscribe(string connectionId)
    {
        var subscription = _subscriptions.GetOrAdd(connectionId, id => new LivePositionsSubscription(id));

        subscription.IsSubscribed = true;
    }

    /// <summary>
    /// Stops the sends to the connection and keeps its entry
    /// </summary>
    /// <param name="connectionId">Id of the SignalR connection</param>
    public void Unsubscribe(string connectionId)
    {
        if (_subscriptions.TryGetValue(connectionId, out var subscription))
        {
            subscription.IsSubscribed = false;
        }
    }

    /// <summary>
    /// Forgets the connection
    /// </summary>
    /// <param name="connectionId">Id of the SignalR connection</param>
    public void Remove(string connectionId)
    {
        _subscriptions.TryRemove(connectionId, out _);
    }

    /// <summary>
    /// Gets a copy of the active subscriptions
    /// </summary>
    /// <returns>The subscriptions that currently receive the live positions</returns>
    public IReadOnlyList<LivePositionsSubscription> GetSubscriptions()
    {
        return [.. _subscriptions.Values.Where(s => s.IsSubscribed)];
    }

    #endregion // Methods
}