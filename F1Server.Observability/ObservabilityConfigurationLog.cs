using Microsoft.Extensions.Logging;

namespace F1Server.Observability;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="ObservabilityConfiguration"/>
/// </summary>
internal static partial class ObservabilityConfigurationLog
{
    #region Methods

    /// <summary>
    /// Logs that the OpenTelemetry logging has been configured
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "OpenTelemetry logging configured successfully.")]
    public static partial void OpenTelemetryLoggingConfigured(this ILogger logger);

    #endregion // Methods
}