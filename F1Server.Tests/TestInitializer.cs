using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Tests.Data;

// The tests share static state (repository caches, the in-memory database), so they run one after another
[assembly: DoNotParallelize]

namespace F1Server.Tests;

/// <summary>
/// Initialization of test assembly
/// </summary>
[TestClass]
public static class TestInitializer
{
    #region Methods

    /// <summary>
    /// Test assembly initializer
    /// </summary>
    /// <param name="context">Test context</param>
    [AssemblyInitialize]
    public static void AssemblyInit(TestContext context)
    {
        Environment.SetEnvironmentVariable("F1SERVER_DATABASE_TYPE", "99");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            dbFactory.InitDatabase();
        }

        SeedTracks();

        var isPrepared = TestData.PrepareDatabase();

        Assert.IsTrue(isPrepared, "Database preparation failed!");
    }

    /// <summary>
    /// Adds the tracks of the game to the in-memory database, a session is recorded only on a known track
    /// </summary>
    private static void SeedTracks()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var trackRepository = dbFactory.GetRepository<TrackRepository>();

            for (var trackNumber = 0; trackNumber <= 42; trackNumber++)
            {
                var isAdded = trackRepository?.Add(new TrackEntity
                                                   {
                                                       TrackNumber = trackNumber,
                                                       Name = $"Test Track {trackNumber}"
                                                   });

                Assert.IsTrue(isAdded, "Track entity could not be added to the database!");
            }
        }
    }

    #endregion // Methods
}