using System.Diagnostics;

using F1Server.Core.Observability;
using F1Server.Data.ViewData;
using F1Server.Service.Tracks;

using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;

namespace F1Server.WebApi.Controllers;

/// <summary>
/// Tracks controller
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class TracksController : ControllerBase
{
    #region Fields

    private readonly ILogger<TracksController> _logger;
    private readonly TrackService _trackService;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="logger">Logging interface</param>
    /// <param name="trackService">Track business logic</param>
    public TracksController(ILogger<TracksController> logger, TrackService trackService)
    {
        _logger = logger;
        _trackService = trackService;
    }

    #endregion // Constructors

    #region Controller methods

    /// <summary>
    /// Get tracks
    /// </summary>
    /// <returns>Tracks</returns>
    [HttpGet]
    public async Task<IEnumerable<TrackViewData>?> Get()
    {
        using var currentActivity = AppActivity.ApiSource.StartActivity(nameof(Get));

        _logger?.LoadingTracks();

        var tracks = await _trackService.GetTracksAsync().ConfigureAwait(false);

        currentActivity?.SetStatus(ActivityStatusCode.Ok);

        _logger?.TracksLoaded(tracks?.Count);

        return tracks;
    }

    /// <summary>
    /// Load track data
    /// </summary>
    /// <param name="trackId">Id of track</param>
    /// <returns>Track data</returns>
    [Route("Track/{trackId}")]
    [HttpGet]
    public async Task<IActionResult> GetTrack(long trackId)
    {
        using var currentActivity = AppActivity.ApiSource.StartActivity(nameof(GetTrack));

        _logger?.LoadingTrack(trackId);

        var trackData = await _trackService.GetTrackAsync(trackId).ConfigureAwait(false);

        currentActivity?.SetStatus(ActivityStatusCode.Ok);

        _logger?.TrackLoaded(trackData != null);

        if (trackData is null)
        {
            return NotFound();
        }

        return Ok(trackData);
    }

    /// <summary>
    /// Load the learned shape of a track of the most recent game version with a learned shape
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <returns>Points of the closed track outline ordered from the start/finish line; not found if no shape was learned yet</returns>
    [Route("Track/{trackId}/Shape")]
    [HttpGet]
    public async Task<IActionResult> GetLatestTrackShape(long trackId)
    {
        using var currentActivity = AppActivity.ApiSource.StartActivity(nameof(GetLatestTrackShape));

        _logger?.LoadingLatestTrackShape(trackId);

        var points = await _trackService.GetLatestTrackShapeAsync(trackId).ConfigureAwait(false);

        currentActivity?.SetStatus(ActivityStatusCode.Ok);

        _logger?.TrackShapeLoaded(points?.Count ?? 0);

        return points is null
                   ? NotFound()
                   : Ok(points);
    }

    /// <summary>
    /// Load the learned shape of a track for a game version, the ids are sent with the live positions
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <param name="gameVersionId">Database id of the game version</param>
    /// <returns>Points of the closed track outline ordered from the start/finish line; not found if the shape was not learned yet</returns>
    [Route("Track/{trackId}/Shape/{gameVersionId}")]
    [HttpGet]
    public async Task<IActionResult> GetTrackShape(long trackId, long gameVersionId)
    {
        using var currentActivity = AppActivity.ApiSource.StartActivity(nameof(GetTrackShape));

        _logger?.LoadingTrackShape(trackId, gameVersionId);

        var points = await _trackService.GetTrackShapeAsync(trackId, gameVersionId).ConfigureAwait(false);

        currentActivity?.SetStatus(ActivityStatusCode.Ok);

        _logger?.TrackShapeLoaded(points?.Count ?? 0);

        return points is null
                   ? NotFound()
                   : Ok(points);
    }

    /// <summary>
    /// Delete the learned shape of a track for a game version, the next session learns it again. Grants no cross-origin access
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <param name="gameVersionId">Database id of the game version</param>
    /// <returns>No content if the shape was deleted; not found if no shape existed; an error status if the deletion failed</returns>
    [Route("Track/{trackId}/Shape/{gameVersionId}")]
    [HttpDelete]
    [DisableCors]
    public async Task<IActionResult> DeleteTrackShape(long trackId, long gameVersionId)
    {
        using var currentActivity = AppActivity.ApiSource.StartActivity(nameof(DeleteTrackShape));

        _logger?.DeletingTrackShape(trackId, gameVersionId);

        var deletedShapes = await _trackService.DeleteTrackShapeAsync(trackId, gameVersionId).ConfigureAwait(false);

        currentActivity?.SetStatus(deletedShapes < 0
                                       ? ActivityStatusCode.Error
                                       : ActivityStatusCode.Ok);

        _logger?.TrackShapeDeleted(deletedShapes);

        if (deletedShapes < 0)
        {
            return StatusCode(StatusCodes.Status500InternalServerError);
        }

        return deletedShapes > 0
                   ? NoContent()
                   : NotFound();
    }

    #endregion // Controller methods
}