using F1Server.Data;
using F1Server.Data.ViewData;
using F1Server.Service.Sessions;

namespace F1Server.Tests.WebApi.Controllers;

/// <summary>
/// Session service counting its session list loads and failing the first of them, to test that a failed load is not cached
/// </summary>
internal sealed class FailingSessionService : SessionService
{
    #region Fields

    /// <summary>
    /// Number of loads that fail before the loads delegate to the base class
    /// </summary>
    private readonly int _failingLoads;

    /// <summary>
    /// Number of loads of the session list, as seen by the callers
    /// </summary>
    private int _loadCount;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="appData">Application data holding the change counter of the session list</param>
    /// <param name="failingLoads">Number of loads that fail, counted from the first load</param>
    public FailingSessionService(F1ServerApplicationData appData, int failingLoads)
        : base(appData)
    {
        _failingLoads = failingLoads;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Gets the number of loads of the session list, the failed ones included
    /// </summary>
    public int LoadCount => Volatile.Read(ref _loadCount);

    #endregion // Properties

    #region SessionService

    /// <inheritdoc/>
    public override async Task<List<SessionViewData>> GetSessionsAsync()
    {
        var load = Interlocked.Increment(ref _loadCount);

        if (load <= _failingLoads)
        {
            throw new InvalidOperationException("The session list could not be loaded by the test double!");
        }

        return await base.GetSessionsAsync().ConfigureAwait(false);
    }

    #endregion // SessionService
}