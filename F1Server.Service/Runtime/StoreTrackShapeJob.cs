using F1Server.Db.Entity.Tables;

using Microsoft.Extensions.Logging;

namespace F1Server.Service.Runtime;

/// <summary>
/// Database writer job storing a learned track shape in the background
/// </summary>
internal class StoreTrackShapeJob : IDatabaseWriterJob
{
    #region Fields

    // Skeleton: removed with the implementation
#pragma warning disable S4487

    /// <summary>
    /// Shape entity to store
    /// </summary>
    private readonly TrackShapeEntity _shape;

    /// <summary>
    /// Logger used to report the outcome
    /// </summary>
    private readonly ILogger? _logger;

#pragma warning restore S4487
    // Skeleton: removed with the implementation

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

    // Skeleton: removed with the implementation
#pragma warning disable S2325, RH2003
    /// <inheritdoc/>
    public Task ExecuteAsync()
    {
        throw new NotImplementedException();
    }
#pragma warning restore S2325, RH2003
    // Skeleton: removed with the implementation

    #endregion // IDatabaseWriterJob
}