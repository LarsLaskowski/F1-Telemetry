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
    [TestMethod]
    public void SessionTypeExtensionsIsRaceWithRaceTypesReturnsTrue()
    {
        Assert.IsTrue(SessionType.Race.IsRace(), "Race should be a race session!");
        Assert.IsTrue(SessionType.Race2.IsRace(), "Race2 should be a race session!");
        Assert.IsTrue(SessionType.Race3.IsRace(), "Race3 should be a race session!");
    }

    /// <summary>
    /// Check that non race session types are not detected as race
    /// </summary>
    [TestMethod]
    public void SessionTypeExtensionsIsRaceWithNonRaceTypesReturnsFalse()
    {
        Assert.IsFalse(SessionType.Unknown.IsRace(), "Unknown should not be a race session!");
        Assert.IsFalse(SessionType.Practice1.IsRace(), "Practice1 should not be a race session!");
        Assert.IsFalse(SessionType.Qualifying1.IsRace(), "Qualifying1 should not be a race session!");
    }

    #endregion // Methods
}