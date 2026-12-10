namespace F1Server.Data.ViewData;

/// <summary>
/// View data of one driver
/// </summary>
public class DriverViewData
{
    #region Properties

    /// <summary>
    /// Participant database id
    /// </summary>
    public long ParticipantId { get; set; }

    /// <summary>
    /// Index in game packet
    /// </summary>
    public int ArrayIndex { get; set; }

    /// <summary>
    /// Driver name
    /// </summary>
    public string DriverName { get; set; } = string.Empty;

    /// <summary>
    /// Car number
    /// </summary>
    public int CarNumber { get; set; }

    /// <summary>
    /// Nationality
    /// </summary>
    public string Nationality { get; set; } = string.Empty;

    /// <summary>
    /// Team name
    /// </summary>
    public string TeamName { get; set; } = string.Empty;

    #endregion // Properties
}