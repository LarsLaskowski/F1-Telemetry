using System.ComponentModel.DataAnnotations.Schema;

using Microsoft.EntityFrameworkCore;

namespace F1Server.Db.Entity.Tables;

/// <summary>
/// Single point of a learned track shape
/// </summary>
[Table("TrackShapePoints")]
[Comment("TrackShapePoints table containing the points of a learned track outline in world coordinates.")]
[Index(nameof(TrackShapeId), nameof(PointIndex), IsUnique = true)]
public class TrackShapePointEntity
{
    #region Properties

    /// <summary>
    /// Id
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Id of the track shape this point belongs to
    /// </summary>
    public long TrackShapeId { get; set; }

    /// <summary>
    /// Position of the point within the closed outline, starting with 0 at the start/finish line
    /// </summary>
    public int PointIndex { get; set; }

    /// <summary>
    /// Lap distance of the point in meters
    /// </summary>
    public float LapDistance { get; set; }

    /// <summary>
    /// World position X in meters
    /// </summary>
    public float PositionX { get; set; }

    /// <summary>
    /// World position Y (height) in meters
    /// </summary>
    public float PositionY { get; set; }

    /// <summary>
    /// World position Z in meters
    /// </summary>
    public float PositionZ { get; set; }

    #endregion // Properties

    #region Navigation properties

    /// <summary>
    /// Track shape
    /// </summary>
    [ForeignKey(nameof(TrackShapeId))]
    public virtual TrackShapeEntity TrackShape { get; set; }

    #endregion // Navigation properties
}