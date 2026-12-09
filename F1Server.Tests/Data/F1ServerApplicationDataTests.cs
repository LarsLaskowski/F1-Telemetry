using F1Server.Data;

namespace F1Server.Tests.Data;

/// <summary>
/// Tests of the shared live state held by the application data
/// </summary>
[TestClass]
public class F1ServerApplicationDataTests
{
    #region Methods

    /// <summary>
    /// Clearing the live session must reset the live session id, the live session data and the live positions
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void F1ServerApplicationDataClearLiveSessionClearsLiveState()
    {
        var appData = new F1ServerApplicationData
                      {
                          LiveSessionId = 42,
                          LiveSessionData = new LiveSessionData(),
                          LivePositions = new LivePositionsData()
                      };

        appData.ClearLiveSession();

        Assert.AreEqual(0, appData.LiveSessionId, "The live session id must be cleared!");
        Assert.IsNull(appData.LiveSessionData, "The live session data must be cleared!");
        Assert.IsNull(appData.LivePositions, "The live positions must be cleared!");
    }

    #endregion // Methods
}