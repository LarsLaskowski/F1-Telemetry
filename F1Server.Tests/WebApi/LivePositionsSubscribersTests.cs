using F1Server.WebApi.Core;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Contains unit tests verifying that the <see cref="LivePositionsSubscribers"/> track the subscriptions per connection
/// </summary>
[TestClass]
public class LivePositionsSubscribersTests
{
    #region Constants

    /// <summary>
    /// Connection id of the test client
    /// </summary>
    private const string ConnectionId = "test-connection";

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Verifies that subscribing twice keeps one subscription
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void LivePositionsSubscribersSubscribeTwiceKeepsOneSubscription()
    {
        var subscribers = new LivePositionsSubscribers();

        subscribers.Subscribe(ConnectionId);
        subscribers.Subscribe(ConnectionId);

        Assert.AreEqual(1, subscribers.Count, "A connection must be tracked once!");
        Assert.HasCount(1, subscribers.GetSubscriptions(), "A connection must have one subscription!");
        Assert.AreEqual(ConnectionId, subscribers.GetSubscriptions()[0].ConnectionId, "The subscription must belong to the connection!");
    }

    /// <summary>
    /// Verifies that an unsubscribed connection is excluded but still tracked, keeping its state
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void LivePositionsSubscribersUnsubscribeExcludesSubscription()
    {
        var subscribers = new LivePositionsSubscribers();

        subscribers.Subscribe(ConnectionId);

        var subscription = subscribers.GetSubscriptions()[0];

        subscribers.Unsubscribe(ConnectionId);

        Assert.IsEmpty(subscribers.GetSubscriptions(), "An unsubscribed connection must not receive the live positions!");
        Assert.AreEqual(1, subscribers.Count, "The entry must be kept for its pending send!");

        subscribers.Subscribe(ConnectionId);

        Assert.AreSame(subscription, subscribers.GetSubscriptions()[0], "Subscribing again must reactivate the existing entry!");
    }

    /// <summary>
    /// Verifies that removing a connection forgets it
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void LivePositionsSubscribersRemoveForgetsConnection()
    {
        var subscribers = new LivePositionsSubscribers();

        subscribers.Subscribe(ConnectionId);
        subscribers.Remove(ConnectionId);
        subscribers.Remove(ConnectionId);

        Assert.AreEqual(0, subscribers.Count, "A removed connection must be forgotten!");
        Assert.IsEmpty(subscribers.GetSubscriptions(), "A removed connection must not receive the live positions!");
    }

    #endregion // Methods
}