using F1Server.Service.Tracks;

namespace F1Server.Tests.WebApi.Controllers;

/// <summary>
/// Track service whose deletion of a track shape fails, to test the answer of a failed deletion
/// </summary>
internal sealed class FailingTrackService : TrackService
{
    #region TrackService

    /// <inheritdoc/>
    public override Task<int> DeleteTrackShapeAsync(long trackId, long gameVersionId)
    {
        return Task.FromResult(-1);
    }

    #endregion // TrackService
}