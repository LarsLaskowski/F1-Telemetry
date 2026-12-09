namespace F1Server.Observability;

// Skeleton: removed with the implementation
#pragma warning disable S3453
/// <summary>
/// Represents the validated observability settings read from the environment variables
/// </summary>
public sealed class ObservabilitySettings
#pragma warning restore S3453
{
    #region Constructor

    // Skeleton: removed with the implementation
#pragma warning disable S1144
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
#pragma warning restore S1144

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
        // Skeleton: removed with the implementation
#pragma warning disable RH2003, S1172
        throw new NotImplementedException();
#pragma warning restore RH2003, S1172
    }

    #endregion // Static methods
}