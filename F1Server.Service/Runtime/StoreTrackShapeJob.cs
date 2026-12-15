using F1Server.Db.Entity;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Processors;
using F1Server.Service.Tracks;

using Microsoft.Extensions.Logging;

namespace F1Server.Service.Runtime;

/// <summary>
/// Database writer job storing a learned track shape in the background
/// </summary>
internal class StoreTrackShapeJob : IDatabaseWriterJob
{
    #region Fields

    /// <summary>
    /// Shape entity to store
    /// </summary>
    private readonly TrackShapeEntity _shape;

    /// <summary>
    /// Logger used to report the outcome
    /// </summary>
    private readonly ILogger? _logger;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="StoreTrackShapeJob"/> class
    /// </summary>
    /// <param name="shape">Shape entity to store</param>
    /// <param name="logger">Logger used to report the outcome</param>
    public StoreTrackShapeJob(TrackShapeEntity shape, ILogger? logger)
    {
        _shape = shape;
        _logger = logger;
    }

    #endregion // Constructors

    #region IDatabaseWriterJob

    /// <inheritdoc/>
    public Task ExecuteAsync()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            if (TrackShapeStorage.StoreShape(dbFactory, _shape))
            {
                _logger?.TrackShapeStored(_shape.TrackId, _shape.SampleCount);
            }
            else
            {
                _logger?.TrackShapeNotStored(_shape.TrackId);
            }
        }

        return Task.CompletedTask;
    }

    #endregion // IDatabaseWriterJob
}