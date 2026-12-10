using System.Globalization;

namespace F1Server.Service.Core;

/// <summary>
/// Formatter for total race times
/// </summary>
public static class RaceTimeFormatter
{
    #region Constants

    /// <summary>
    /// Format string for the minutes, seconds and milliseconds part of a race time
    /// </summary>
    private const string MinutesFormat = @"mm\:ss\.fff";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Format a total race time given in seconds, races shorter than one hour keep the compact minutes format
    /// </summary>
    /// <param name="totalRaceTimeSeconds">Total race time in seconds</param>
    /// <returns>Formatted total race time</returns>
    public static string FormatTotalRaceTime(double totalRaceTimeSeconds)
    {
        return FormatTotalRaceTime(TimeSpan.FromSeconds(totalRaceTimeSeconds));
    }

    /// <summary>
    /// Format a total race time, races shorter than one hour keep the compact minutes format
    /// </summary>
    /// <param name="totalRaceTime">Total race time</param>
    /// <returns>Formatted total race time</returns>
    public static string FormatTotalRaceTime(TimeSpan totalRaceTime)
    {
        var minutesPart = totalRaceTime.ToString(MinutesFormat, CultureInfo.InvariantCulture);

        return totalRaceTime.TotalHours < 1 ? minutesPart : $"{(int)totalRaceTime.TotalHours}:{minutesPart}";
    }

    /// <summary>
    /// Format a time difference with its sign
    /// </summary>
    /// <param name="differenceMilliseconds">Difference in milliseconds</param>
    /// <returns>Formatted signed time difference</returns>
    public static string FormatSignedTimeDifference(long differenceMilliseconds)
    {
        var sign = differenceMilliseconds < 0 ? "-" : "+";
        var absolute = TimeSpan.FromMilliseconds(Math.Abs(differenceMilliseconds));

        if (differenceMilliseconds == 0)
        {
            return "0.000";
        }

        var format = absolute.TotalMinutes < 1 ? @"s\.fff" : @"m\:ss\.fff";

        return sign + absolute.ToString(format, CultureInfo.InvariantCulture);
    }

    #endregion // Static methods
}