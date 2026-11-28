using System.ComponentModel.DataAnnotations.Schema;

using Microsoft.EntityFrameworkCore;

namespace F1Server.Db.Entity.Tables;

/// <summary>
/// Learned shape of a track, built from the world positions of the cars ordered by their lap distance
/// </summary>
[Table("TrackShapes")]
[Comment("TrackShapes table containing the track outline learned from the car positions of a game version.")]
[Index(nameof(TrackId), nameof(GameVersionId), IsUnique = true)]
[Index(nameof(GameVersionId))]
public class TrackShapeEntity
{
    #region Properties

    /// <summary>
    /// Id
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Id of track
    /// </summary>
    public long TrackId { get; set; }

    /// <summary>
    /// Id of the game, the world coordinates of a track can change with every game version
    /// </summary>
    public long GameVersionId { get; set; }

    /// <summary>
    /// Length of the track in meters as reported by the game
    /// </summary>
    public int TrackLength { get; set; }

    /// <summary>
    /// Distance between two consecutive shape points in meters
    /// </summary>
    public float PointSpacing { get; set; }

    /// <summary>
    /// Number of car positions the shape was learned from
    /// </summary>
    public int SampleCount { get; set; }

    /// <summary>
    /// Creation timestamp
    /// </summary>
    public DateTime CreationTimestamp { get; set; }

    #endregion // Properties

    #region Navigation properties

    /// <summary>
    /// Track
    /// </summary>
    [ForeignKey(nameof(TrackId))]
    [DeleteBehavior(DeleteBehavior.NoAction)]
    public virtual TrackEntity Track { get; set; }

    /// <summary>
    /// Game version
    /// </summary>
    [ForeignKey(nameof(GameVersionId))]
    [DeleteBehavior(DeleteBehavior.NoAction)]
    public virtual GameVersionEntity GameVersion { get; set; }

    /// <summary>
    /// Points of the closed track outline, ordered by <see cref="TrackShapePointEntity.PointIndex"/>
    /// </summary>
    public virtual ICollection<TrackShapePointEntity> Points { get; } = [];

    #endregion // Navigation properties
}