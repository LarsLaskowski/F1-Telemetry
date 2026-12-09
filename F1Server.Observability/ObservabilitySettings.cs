using System.Globalization;

namespace F1Server.Observability;

/// <summary>
/// Represents the validated observability settings read from the environment variables
/// </summary>
public sealed class ObservabilitySettings
{
    #region Consts

    /// <summary>
    /// Name of the variable holding the traces endpoint
    /// </summary>
    private const string TracesVariable = "F1SERVER_OTLP_TRACES_URL";

    /// <summary>
    /// Name of the variable holding the metrics endpoint
    /// </summary>
    private const string MetricsVariable = "F1SERVER_OTLP_METRICS_URL";

    /// <summary>
    /// Name of the variable holding the logging endpoint
    /// </summary>
    private const string LoggingVariable = "F1SERVER_OTLP_LOGGING_URL";

    /// <summary>
    /// Name of the variable holding the traces endpoint of earlier versions
    /// </summary>
    private const string LegacyVariable = "F1SERVER_OTLP_URL";

    /// <summary>
    /// Name of the variable holding the target
    /// </summary>
    private const string TargetVariable = "F1SERVER_OTLP_TARGET";

    #endregion // Consts

    #region Constructor

    /// <summary>
    /// Initializes a new instance of the <see cref="ObservabilitySettings"/> class
    /// </summary>
    /// <param name="tracesEndpoint">Endpoint for traces</param>
    /// <param name="metricsEndpoint">Endpoint for metrics</param>
    /// <param name="loggingEndpoint">Endpoint for logging</param>
    /// <param name="target">Target receiving traces and metrics</param>
    private ObservabilitySettings(Uri? tracesEndpoint, Uri? metricsEndpoint, Uri? loggingEndpoint, TracingTarget target)
    {
        TracesEndpoint = tracesEndpoint;
        MetricsEndpoint = metricsEndpoint;
        LoggingEndpoint = loggingEndpoint;
        Target = target;
    }

    #endregion // Constructor

    #region Properties

    /// <summary>
    /// Gets the endpoint for traces, null when not set or invalid
    /// </summary>
    public Uri? TracesEndpoint { get; }

    /// <summary>
    /// Gets the endpoint for metrics, null when not set or invalid
    /// </summary>
    public Uri? MetricsEndpoint { get; }

    /// <summary>
    /// Gets the endpoint for logging, null when not set or invalid
    /// </summary>
    public Uri? LoggingEndpoint { get; }

    /// <summary>
    /// Gets the target receiving traces and metrics
    /// </summary>
    public TracingTarget Target { get; }

    /// <summary>
    /// Gets a value indicating whether the target is console or OpenTelemetry and at least one endpoint is set
    /// </summary>
    public bool IsEnabled => Target is TracingTarget.Console or TracingTarget.OpenTelemetry
                             && (TracesEndpoint is not null || MetricsEndpoint is not null || LoggingEndpoint is not null);

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Reads and validates the observability settings
    /// </summary>
    /// <param name="readVariable">Function returning the value of an environment variable</param>
    /// <param name="errorOutput">Writer receiving one line per invalid setting</param>
    /// <returns>The validated settings</returns>
    public static ObservabilitySettings Read(Func<string, string?> readVariable, TextWriter errorOutput)
    {
        var tracesEndpoint = ReadEndpoint(readVariable, errorOutput, TracesVariable, "traces", out var tracesSet);

        if (tracesSet == false)
        {
            tracesEndpoint = ReadEndpoint(readVariable, errorOutput, LegacyVariable, "traces", out _);
        }

        var metricsEndpoint = ReadEndpoint(readVariable, errorOutput, MetricsVariable, "metrics", out _);
        var loggingEndpoint = ReadEndpoint(readVariable, errorOutput, LoggingVariable, "logs", out _);
        var target = ReadTarget(readVariable, errorOutput);

        return new ObservabilitySettings(tracesEndpoint, metricsEndpoint, loggingEndpoint, target);
    }

    /// <summary>
    /// Reads one endpoint variable
    /// </summary>
    /// <param name="readVariable">Function returning the value of an environment variable</param>
    /// <param name="errorOutput">Writer receiving the line of an invalid value</param>
    /// <param name="variable">Name of the variable</param>
    /// <param name="signal">Name of the signal reported when the value is invalid</param>
    /// <param name="isSet">Whether the variable holds a non-blank value</param>
    /// <returns>The endpoint, null when not set or invalid</returns>
    private static Uri? ReadEndpoint(Func<string, string?> readVariable, TextWriter errorOutput, string variable, string signal, out bool isSet)
    {
        var value = readVariable(variable);

        isSet = string.IsNullOrWhiteSpace(value) == false;

        if (isSet == false)
        {
            return null;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return uri;
        }

        errorOutput.WriteLine($"Observability: {variable} is not an absolute http or https URL, {signal} are not exported");

        return null;
    }

    /// <summary>
    /// Reads the target variable
    /// </summary>
    /// <param name="readVariable">Function returning the value of an environment variable</param>
    /// <param name="errorOutput">Writer receiving the line of an invalid value</param>
    /// <returns>The target, <see cref="TracingTarget.NotSet"/> when not set or invalid</returns>
    private static TracingTarget ReadTarget(Func<string, string?> readVariable, TextWriter errorOutput)
    {
        var value = readVariable(TargetVariable);

        if (string.IsNullOrWhiteSpace(value))
        {
            return TracingTarget.NotSet;
        }

        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            && (number == (int)TracingTarget.Console || number == (int)TracingTarget.OpenTelemetry))
        {
            return (TracingTarget)number;
        }

        errorOutput.WriteLine("Observability: F1SERVER_OTLP_TARGET must be 1 (console) or 3 (OpenTelemetry), OpenTelemetry stays off");

        return TracingTarget.NotSet;
    }

    #endregion // Static methods
}