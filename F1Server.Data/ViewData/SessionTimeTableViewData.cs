namespace F1Server.Data.ViewData;

/// <summary>
/// Time table of one finished session
/// </summary>
public class SessionTimeTableViewData
{
    #region Properties

    /// <summary>
    /// Participants in session
    /// </summary>
    public List<DriverViewData> Drivers { get; } = [];

    /// <summary>
    /// Time table
    /// </summary>
    public List<FinalClassificationViewData> TimeTable { get; } = [];

    #endregion // Properties
}