using F1Server.Core;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service;
using F1Server.Service.Cache;
using F1Server.Telemetry;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests;

/// <summary>
/// Tests of the start-up result of <see cref="TelemetryClient"/>
/// </summary>
[TestClass]
public class TelemetryClientStartupTests
{
    #region Constants

    /// <summary>
    /// Game id of the nationality used to probe whether the nationality cache has been loaded
    /// </summary>
    private const int ProbeNationalityGameId = 9722;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a service provider with the services a <see cref="TelemetryClient"/> needs
    /// </summary>
    /// <returns>Service provider</returns>
    private static ServiceProvider CreateServiceProvider()
    {
        var services = new ServiceCollection();

        services.AddSingleton(new F1ServerApplicationData());
        services.AddSingleton(new PacketAnalyzer());
        services.AddSingleton(new TelemetryConfiguration());

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Runs <see cref="TelemetryClient.Startup(Action)"/> on a new client and returns the client's result
    /// </summary>
    /// <param name="useDatabase">Whether the client uses the database</param>
    /// <param name="initializeDatabase">Database initialization passed to the start-up</param>
    /// <param name="lastError">Last error of the client after the start-up</param>
    /// <returns>Result of the start-up</returns>
    private static bool RunStartup(bool useDatabase, Action initializeDatabase, out string lastError)
    {
        using (var serviceProvider = CreateServiceProvider())
        {
            using (var telemetryClient = new TelemetryClient(serviceProvider, useDatabase, false))
            {
                var isStarted = telemetryClient.Startup(initializeDatabase);

                lastError = telemetryClient.LastError;

                return isStarted;
            }
        }
    }

    /// <summary>
    /// Determines whether the nationality cache was loaded before this call: a probe nationality is added to the
    /// database, so a cache loaded earlier does not know it, while a cache loaded now does. The probe is removed and
    /// the cache cleared afterwards
    /// </summary>
    /// <returns><see langword="true"/> if the cache had already been loaded</returns>
    private static bool WasNationalityCacheLoaded()
    {
        try
        {
            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                var probe = new NationalityEntity
                            {
                                NationalityGameId = ProbeNationalityGameId,
                                Name = "StartupCacheProbe"
                            };

                dbFactory.GetRepository<NationalityRepository>()?.Add(probe);
            }

            return NationalityRepositoryCache.GetByGameId(ProbeNationalityGameId) is null;
        }
        finally
        {
            using (var dbFactory = RepositoryFactory.CreateInstance())
            {
                dbFactory.GetRepository<NationalityRepository>()?.Remove(n => n.NationalityGameId == ProbeNationalityGameId);
            }

            NationalityRepositoryCache.Clear();
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that a failing database initialization makes the start-up fail, keeps the error and loads no
    /// reference data
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TelemetryClientStartupFailingInitializationReturnsFalse()
    {
        Exception? thrownException = null;

        NationalityRepositoryCache.Clear();

        var isStarted = RunStartup(true,
                                   () =>
                                   {
                                       thrownException = new InvalidOperationException("Database initialization failed");

                                       throw thrownException;
                                   },
                                   out var lastError);

        Assert.IsFalse(isStarted, "A failing database initialization must make the start-up fail!");
        Assert.IsNotNull(thrownException, "The database initialization must have been called!");
        Assert.AreEqual(thrownException.ToString(), lastError, "The last error must hold the text of the initialization exception!");
        Assert.IsFalse(WasNationalityCacheLoaded(), "No reference data may be loaded after a failing database initialization!");
    }

    /// <summary>
    /// Test to verify that a succeeding database initialization makes the start-up succeed
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TelemetryClientStartupSucceedingInitializationReturnsTrue()
    {
        var callCount = 0;

        var isStarted = RunStartup(true, () => callCount++, out var lastError);

        Assert.IsTrue(isStarted, "A succeeding database initialization must make the start-up succeed!");
        Assert.AreEqual(1, callCount, "The database initialization must be called once!");
        Assert.IsTrue(string.IsNullOrEmpty(lastError), $"A succeeding start-up must not set a last error: {lastError}");
    }

    /// <summary>
    /// Test to verify that the start-up without database succeeds without initializing the database
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TelemetryClientStartupWithoutDatabaseSkipsInitialization()
    {
        var callCount = 0;

        var isStarted = RunStartup(false, () => callCount++, out _);

        Assert.IsTrue(isStarted, "The start-up without database must succeed!");
        Assert.AreEqual(0, callCount, "The database initialization must not be called without database!");
    }

    #endregion // Methods
}