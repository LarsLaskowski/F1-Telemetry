namespace F1Server.Service.Processors;

/// <summary>
/// Combines the minute and millisecond part of a sector time that the game sends separately
/// </summary>
internal static class SectorTimeConverter
{
    #region Constants

    /// <summary>
    /// Milliseconds per minute
    /// </summary>
    private const int MillisecondsPerMinute = 60000;

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Combine the millisecond part and the whole-minute part of a sector time
    /// </summary>
    /// <param name="millisecondsPart">Millisecond part</param>
    /// <param name="minutesPart">Whole-minute part</param>
    /// <returns>Sector time in milliseconds</returns>
    internal static uint ToMilliseconds(ushort millisecondsPart, ushort minutesPart)
    {
        return (uint)(minutesPart * MillisecondsPerMinute) + millisecondsPart;
    }

    #endregion // Methods
}