namespace F1Server.WebApi.Controllers;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="LiveSessionDataController"/>
/// </summary>
internal static partial class LiveSessionDataControllerLog
{
    #region Methods

    /// <summary>
    /// Logs the request of the live session data
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Requesing live session data...")]
    public static partial void RequestingLiveSessionData(this ILogger logger);

    /// <summary>
    /// Logs that no live session data is available
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Live session data is not available.")]
    public static partial void LiveSessionDataUnavailable(this ILogger logger);

    #endregion // Methods
}