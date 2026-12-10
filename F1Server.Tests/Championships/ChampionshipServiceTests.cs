using F1Server.Core.Enumerations;
using F1Server.Data;
using F1Server.Service.Championships;
using F1Server.Tests.Data;
using F1Server.Tests.WebApi.Controllers;

using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.Championships;

/// <summary>
/// Contains unit tests verifying that the championship business logic rejects unusable request data before it touches
/// the database
/// </summary>
[TestClass]
public class ChampionshipServiceTests
{
    #region Constants

    /// <summary>
    /// Name of the log event written for a track number no stored track has
    /// </summary>
    private const string UnknownTrackEventName = "UnknownTrackNumber";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates the entity graph read by the tests in this class
    /// </summary>
    /// <param name="context">Test context</param>
    /// <returns>Task</returns>
    [ClassInitialize]
    public static async Task ClassInit(TestContext context)
    {
        await ControllerTestData.EnsureCreatedAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Creates a service instance
    /// </summary>
    /// <returns>Service</returns>
    private static ChampionshipService CreateService()
    {
        return new ChampionshipService(NullLogger<ChampionshipService>.Instance);
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that championship data without enough tracks is rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipServiceCreateChampionshipWithTooFewTracksReturnsInvalidData()
    {
        var service = CreateService();

        var result = await service.CreateChampionshipAsync(new ChampionshipCreateData
                                                           {
                                                               GameVersionId = 1,
                                                               Mode = (int)ChampionshipMode.Career,
                                                               Tracks = [1, 2, 3]
                                                           })
                                  .ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "A championship with less than six tracks should be rejected!");
    }

    /// <summary>
    /// Verifies that championship data without a game version is rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipServiceCreateChampionshipWithoutGameVersionReturnsInvalidData()
    {
        var service = CreateService();

        var result = await service.CreateChampionshipAsync(new ChampionshipCreateData
                                                           {
                                                               GameVersionId = 0,
                                                               Mode = (int)ChampionshipMode.Career,
                                                               Tracks = [1, 2, 3, 4, 5, 6]
                                                           })
                                  .ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "A championship without a game version should be rejected!");
    }

    /// <summary>
    /// Verifies that a missing request body is rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipServiceCreateChampionshipWithoutDataReturnsInvalidData()
    {
        var service = CreateService();

        var result = await service.CreateChampionshipAsync(null).ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "A championship without data should be rejected!");
    }

    /// <summary>
    /// Verifies that an invalid session id is rejected before the database is queried
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipServiceAddSessionToChampionshipWithInvalidSessionReturnsInvalidSession()
    {
        var result = await ChampionshipService.AddSessionToChampionshipAsync(0).ConfigureAwait(false);

        Assert.AreEqual(ChampionshipSessionResult.InvalidSession, result, "A session id of zero should be rejected!");
    }

    /// <summary>
    /// Verifies that a mode that is no championship mode is rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipServiceCreateChampionshipWithUndefinedModeReturnsInvalidData()
    {
        var result = await CreateService().CreateChampionshipAsync(new ChampionshipCreateData
                                                                   {
                                                                       GameVersionId = 1,
                                                                       Mode = 7,
                                                                       Tracks = [1, 2, 3, 4, 5, 6]
                                                                   })
                                          .ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "A mode that is no championship mode should be rejected!");
    }

    /// <summary>
    /// Verifies that data without a track list is rejected before any database access
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipServiceCreateChampionshipWithoutTracksReturnsInvalidData()
    {
        var result = await CreateService().CreateChampionshipAsync(new ChampionshipCreateData
                                                                   {
                                                                       GameVersionId = 1,
                                                                       Mode = (int)ChampionshipMode.Career,
                                                                       Tracks = null
                                                                   })
                                          .ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "Data without a track list should be rejected!");
    }

    /// <summary>
    /// Verifies that a track number named twice is rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipServiceCreateChampionshipWithDuplicateTrackReturnsInvalidData()
    {
        var result = await CreateService().CreateChampionshipAsync(new ChampionshipCreateData
                                                                   {
                                                                       GameVersionId = 1,
                                                                       Mode = (int)ChampionshipMode.Career,
                                                                       Tracks = [1, 2, 3, 4, 5, 5]
                                                                   })
                                          .ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "A track number named twice should be rejected!");
    }

    /// <summary>
    /// Verifies that more than 64 tracks are rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipServiceCreateChampionshipWithTooManyTracksReturnsInvalidData()
    {
        var result = await CreateService().CreateChampionshipAsync(new ChampionshipCreateData
                                                                   {
                                                                       GameVersionId = 1,
                                                                       Mode = (int)ChampionshipMode.Career,
                                                                       Tracks = [.. Enumerable.Range(1, 65).Select(number => (long)number)]
                                                                   })
                                          .ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "More than 64 tracks should be rejected!");
    }

    /// <summary>
    /// Verifies that the check stops at the first unknown track number and logs only that one
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipServiceCreateChampionshipWithUnknownTracksLogsFirstUnknownOnly()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3817);
        var logger = new TypedRecordingLogger<ChampionshipService>();

        List<long> trackNumbers = [.. ControllerTestData.AddTracks(4), 999101, 999102];

        var result = await new ChampionshipService(logger).CreateChampionshipAsync(new ChampionshipCreateData
                                                                                   {
                                                                                       GameVersionId = gameVersionId,
                                                                                       Mode = (int)ChampionshipMode.Career,
                                                                                       Tracks = trackNumbers
                                                                                   })
                                                          .ConfigureAwait(false);

        Assert.AreEqual(ChampionshipCreateResult.InvalidData, result, "Unknown track numbers should be rejected!");
        Assert.ContainsSingle(logger.EventNames.Where(name => name == UnknownTrackEventName), "Only the first unknown track number should be logged!");
    }

    #endregion // Methods
}