using System.Security.Claims;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Context of a hub method call of a single test client
/// </summary>
internal sealed class TestHubCallerContext : HubCallerContext
{
    #region Fields

    /// <summary>
    /// Connection id of the test client
    /// </summary>
    private readonly string _connectionId;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="connectionId">Connection id of the test client</param>
    public TestHubCallerContext(string connectionId)
    {
        _connectionId = connectionId;
    }

    #endregion // Constructors

    #region HubCallerContext

    /// <inheritdoc/>
    public override string ConnectionId => _connectionId;

    /// <inheritdoc/>
    public override string? UserIdentifier => null;

    /// <inheritdoc/>
    public override ClaimsPrincipal? User => null;

    /// <inheritdoc/>
    public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();

    /// <inheritdoc/>
    public override IFeatureCollection Features { get; } = new FeatureCollection();

    /// <inheritdoc/>
    public override CancellationToken ConnectionAborted => CancellationToken.None;

    /// <inheritdoc/>
    public override void Abort()
    {
        // The test client has no connection that could be aborted
    }

    #endregion // HubCallerContext
}