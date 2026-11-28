using F1Server.Db.Entity.Queryable.Base;
using F1Server.Db.Entity.Tables;

namespace F1Server.Db.Entity.Queryable;

/// <summary>
/// Queryable for accessing track shape entity
/// </summary>
public class TrackShapeQueryable : QueryableBase<TrackShapeEntity>
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="queryable">Queryable object</param>
    public TrackShapeQueryable(IQueryable<TrackShapeEntity> queryable)
        : base(queryable)
    {
    }

    #endregion // Constructors
}