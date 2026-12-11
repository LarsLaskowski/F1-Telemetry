using F1Server.Data;
using F1Server.Tests.WebApi.Controllers;
using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.SignalR;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Contains unit tests verifying that the clients of the <see cref="LiveSessionHub"/> subscribe to the live positions
/// </summary>
[TestClass]
public class LiveSessionHubTests
{
    #region Constants

    /// <summary>
    /// Connection id of the test client
    /// </summary>
    private const string ConnectionId = "test-connection";

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Verifies that a subscribing client is added to the group of the live positions and removed when unsubscribing
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task LiveSessionHubSubscribeLivePositionsAddsClientToGroupAsync()
    {
        List<(string ConnectionId, string GroupName, bool IsAdded)> expectedChanges = [
                                                                                          (ConnectionId, LiveSessionHub.LivePositionsGroup, true),
                                                                                          (ConnectionId, LiveSessionHub.LivePositionsGroup, false)
                                                                                      ];

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = new LiveSessionHub(new F1ServerApplicationData()))
            {
                hub.Context = new TestHubCallerContext(ConnectionId);
                hub.Groups = ((IHubContext<LiveSessionHub>)hubContext).Groups;

                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);
                await hub.UnsubscribeLivePositionsAsync().ConfigureAwait(false);
            }

            Assert.AreSequenceEqual(expectedChanges, hubContext.GroupChanges.ToList(), "The client must be added to the group of the live positions and removed again!");
        }
    }

    #endregion // Methods
}