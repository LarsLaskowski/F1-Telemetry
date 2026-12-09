using F1Server.Data.ViewData;

namespace F1Server.WebApi.Core;

/// <summary>
/// Cached session list together with the session list version it was loaded under
/// </summary>
public sealed class SessionListCacheData
{
    #region Properties

    /// <summary>
    /// Gets or sets the session list version the sessions were loaded under
    /// </summary>
    public long Version { get; set; }

    /// <summary>
    /// Gets or sets the loaded sessions
    /// </summary>
    public List<SessionViewData> Sessions { get; set; } = [];

    #endregion // Properties
}