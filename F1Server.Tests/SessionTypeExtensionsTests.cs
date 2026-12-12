using F1Server.Core.Enumerations;
using F1Server.Core.Utils;

namespace F1Server.Tests;

/// <summary>
/// Tests for the session type extension methods
/// </summary>
[TestClass]
public class SessionTypeExtensionsTests
{
    #region Methods

    /// <summary>
    /// Check that all race session types are detected as race
    /// </summary>
    /// <param name="sessionType">Session type</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow(SessionType.Race)]
    [DataRow(SessionType.Race2)]
    [DataRow(SessionType.Race3)]
    public void SessionTypeExtensionsIsRaceWithRaceTypesReturnsTrue(SessionType sessionType)
    {
        Assert.IsTrue(sessionType.IsRace(), $"{sessionType} should be a race session!");
    }

    /// <summary>
    /// Check that non race session types are not detected as race
    /// </summary>
    /// <param name="sessionType">Session type</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow(SessionType.Sprint)]
    [DataRow(SessionType.Unknown)]
    [DataRow(SessionType.Practice1)]
    [DataRow(SessionType.Qualifying1)]
    public void SessionTypeExtensionsIsRaceWithNonRaceTypesReturnsFalse(SessionType sessionType)
    {
        Assert.IsFalse(sessionType.IsRace(), $"{sessionType} should not be a race session!");
    }

    #endregion // Methods
}