using F1Server.Observability;

namespace F1Server.Tests.Observability;

/// <summary>
/// Class to test the validation of the observability settings
/// </summary>
[TestClass]
public class ObservabilitySettingsTests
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
    /// Name of the variable holding the legacy traces endpoint
    /// </summary>
    private const string LegacyVariable = "F1SERVER_OTLP_URL";

    /// <summary>
    /// Name of the variable holding the target
    /// </summary>
    private const string TargetVariable = "F1SERVER_OTLP_TARGET";

    /// <summary>
    /// A valid endpoint
    /// </summary>
    private const string ValidEndpoint = "http://otel-collector:4317";

    #endregion // Consts

    #region Static methods

    /// <summary>
    /// Reads the settings from the given variables
    /// </summary>
    /// <param name="errorOutput">Writer receiving the reported lines</param>
    /// <param name="variables">Variable names and values, a variable not listed is not set</param>
    /// <returns>The settings</returns>
    private static ObservabilitySettings ReadSettings(StringWriter errorOutput, params (string Name, string? Value)[] variables)
    {
        var values = variables.ToDictionary(v => v.Name, v => v.Value);

        return ObservabilitySettings.Read(name => values.GetValueOrDefault(name), errorOutput);
    }

    /// <summary>
    /// Gets the lines of the error output
    /// </summary>
    /// <param name="errorOutput">The writer to read</param>
    /// <returns>The written lines</returns>
    private static string[] GetLines(StringWriter errorOutput)
    {
        return errorOutput.ToString().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Gets the endpoint of a signal
    /// </summary>
    /// <param name="settings">The settings</param>
    /// <param name="signal">traces, metrics or logs</param>
    /// <returns>The endpoint of the signal</returns>
    private static Uri? GetEndpoint(ObservabilitySettings settings, string signal)
    {
        return signal switch
               {
                   "traces" => settings.TracesEndpoint,
                   "metrics" => settings.MetricsEndpoint,
                   _ => settings.LoggingEndpoint
               };
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// A value that is not an absolute http or https URL skips the signal and reports exactly one line
    /// </summary>
    /// <param name="variable">The variable holding the value</param>
    /// <param name="value">The invalid value</param>
    /// <param name="signal">The signal the variable feeds</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(TracesVariable, "otel-collector:4317", "traces")]
    [DataRow(TracesVariable, "localhost", "traces")]
    [DataRow(TracesVariable, "/otel", "traces")]
    [DataRow(TracesVariable, "ftp://host:4317", "traces")]
    [DataRow(TracesVariable, "http://", "traces")]
    [DataRow(TracesVariable, "not a url", "traces")]
    [DataRow(MetricsVariable, "otel-collector:4317", "metrics")]
    [DataRow(MetricsVariable, "localhost", "metrics")]
    [DataRow(MetricsVariable, "/otel", "metrics")]
    [DataRow(MetricsVariable, "ftp://host:4317", "metrics")]
    [DataRow(MetricsVariable, "http://", "metrics")]
    [DataRow(MetricsVariable, "not a url", "metrics")]
    [DataRow(LoggingVariable, "otel-collector:4317", "logs")]
    [DataRow(LoggingVariable, "localhost", "logs")]
    [DataRow(LoggingVariable, "/otel", "logs")]
    [DataRow(LoggingVariable, "ftp://host:4317", "logs")]
    [DataRow(LoggingVariable, "http://", "logs")]
    [DataRow(LoggingVariable, "not a url", "logs")]
    [DataRow(LegacyVariable, "otel-collector:4317", "traces")]
    [DataRow(LegacyVariable, "localhost", "traces")]
    [DataRow(LegacyVariable, "/otel", "traces")]
    [DataRow(LegacyVariable, "ftp://host:4317", "traces")]
    [DataRow(LegacyVariable, "http://", "traces")]
    [DataRow(LegacyVariable, "not a url", "traces")]
    public void ObservabilitySettingsReadInvalidEndpointSkipsSignalAndReports(string variable, string value, string signal)
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, "3"), (variable, value));

        var lines = GetLines(errorOutput);

        Assert.IsNull(GetEndpoint(settings, signal), $"The invalid value '{value}' of {variable} must leave the {signal} endpoint null!");
        Assert.HasCount(1, lines, "Exactly one line must be reported for one invalid variable!");
        Assert.AreEqual($"Observability: {variable} is not an absolute http or https URL, {signal} are not exported", lines[0], "The reported line must name the variable and the skipped signal!");
        Assert.DoesNotContain(value, errorOutput.ToString(), "The invalid value must never be printed!");
    }

    /// <summary>
    /// An invalid endpoint leaves the endpoints of the other signals unchanged
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ObservabilitySettingsReadInvalidEndpointKeepsOtherSignals()
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput,
                                    (TargetVariable, "3"),
                                    (TracesVariable, "not a url"),
                                    (MetricsVariable, ValidEndpoint),
                                    (LoggingVariable, "https://collector.example:4317"));

        Assert.IsNull(settings.TracesEndpoint, "The invalid traces endpoint must be null!");
        Assert.AreEqual(new Uri(ValidEndpoint), settings.MetricsEndpoint, "The metrics endpoint must be unchanged!");
        Assert.AreEqual(new Uri("https://collector.example:4317"), settings.LoggingEndpoint, "The logging endpoint must be unchanged!");
        Assert.IsTrue(settings.IsEnabled, "A remaining valid endpoint with target 3 must keep OpenTelemetry enabled!");
    }

    /// <summary>
    /// A valid absolute http or https URL is returned as a Uri without a line
    /// </summary>
    /// <param name="variable">The variable holding the value</param>
    /// <param name="value">The valid value</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow(TracesVariable, "http://otel-collector:4317")]
    [DataRow(TracesVariable, "https://collector.example:4317")]
    [DataRow(TracesVariable, "HTTP://otel:4317")]
    [DataRow(MetricsVariable, "http://otel-collector:4317")]
    [DataRow(MetricsVariable, "https://collector.example:4317")]
    [DataRow(MetricsVariable, "HTTP://otel:4317")]
    [DataRow(LoggingVariable, "http://otel-collector:4317")]
    [DataRow(LoggingVariable, "https://collector.example:4317")]
    [DataRow(LoggingVariable, "HTTP://otel:4317")]
    [DataRow(LegacyVariable, "http://otel-collector:4317")]
    [DataRow(LegacyVariable, "https://collector.example:4317")]
    [DataRow(LegacyVariable, "HTTP://otel:4317")]
    public void ObservabilitySettingsReadValidEndpointReturnsUri(string variable, string value)
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, "3"), (variable, value));

        var endpoint = variable switch
                       {
                           MetricsVariable => settings.MetricsEndpoint,
                           LoggingVariable => settings.LoggingEndpoint,
                           _ => settings.TracesEndpoint
                       };

        Assert.AreEqual(new Uri(value), endpoint, $"The valid value of {variable} must be returned as a Uri!");
        Assert.IsEmpty(errorOutput.ToString(), "A valid value must write no line!");
    }

    /// <summary>
    /// An invalid legacy variable is not read while the traces variable holds a valid value
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void ObservabilitySettingsReadValidTracesUrlIgnoresInvalidLegacyUrl()
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, "3"), (TracesVariable, ValidEndpoint), (LegacyVariable, "not a url"));

        Assert.AreEqual(new Uri(ValidEndpoint), settings.TracesEndpoint, "The valid traces variable must win!");
        Assert.IsEmpty(errorOutput.ToString(), "An invalid legacy variable must write no line while the traces variable is valid!");
    }

    /// <summary>
    /// An invalid traces variable with a valid legacy variable writes the line of the traces variable only
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void ObservabilitySettingsReadInvalidTracesUrlIgnoresLegacyUrl()
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, "3"), (TracesVariable, "not a url"), (LegacyVariable, ValidEndpoint));

        var lines = GetLines(errorOutput);

        Assert.IsNull(settings.TracesEndpoint, "An invalid traces variable must not fall back to the legacy variable!");
        Assert.HasCount(1, lines, "Exactly one line must be reported!");
        Assert.AreEqual($"Observability: {TracesVariable} is not an absolute http or https URL, traces are not exported", lines[0], "The line must name the traces variable!");
    }

    /// <summary>
    /// An unset, empty or whitespace-only endpoint is not set: null without a line
    /// </summary>
    /// <param name="value">The blank value</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void ObservabilitySettingsReadBlankEndpointReturnsNullWithoutReport(string? value)
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, "3"), (TracesVariable, value), (MetricsVariable, value), (LoggingVariable, value), (LegacyVariable, value));

        Assert.IsNull(settings.TracesEndpoint, "A blank traces endpoint must be null!");
        Assert.IsNull(settings.MetricsEndpoint, "A blank metrics endpoint must be null!");
        Assert.IsNull(settings.LoggingEndpoint, "A blank logging endpoint must be null!");
        Assert.IsEmpty(errorOutput.ToString(), "A blank endpoint must write no line!");
    }

    /// <summary>
    /// A blank traces variable falls back to the legacy variable
    /// </summary>
    /// <param name="value">The blank traces value</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void ObservabilitySettingsReadBlankTracesUrlUsesLegacyUrl(string? value)
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, "3"), (TracesVariable, value), (LegacyVariable, ValidEndpoint));

        Assert.AreEqual(new Uri(ValidEndpoint), settings.TracesEndpoint, "A not set traces variable must fall back to the legacy variable!");
        Assert.IsEmpty(errorOutput.ToString(), "The fallback must write no line!");
    }

    /// <summary>
    /// The target values 1 and 3 give the console and OpenTelemetry targets
    /// </summary>
    /// <param name="value">The target value</param>
    /// <param name="expected">The expected target</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow("1", TracingTarget.Console)]
    [DataRow("3", TracingTarget.OpenTelemetry)]
    public void ObservabilitySettingsReadKnownTargetReturnsTarget(string value, TracingTarget expected)
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, value), (TracesVariable, ValidEndpoint));

        Assert.AreEqual(expected, settings.Target, "A known target value must be returned!");
        Assert.IsTrue(settings.IsEnabled, "A known target with an endpoint must be enabled!");
        Assert.IsEmpty(errorOutput.ToString(), "A known target must write no line!");
    }

    /// <summary>
    /// Any other target value disables OpenTelemetry and reports exactly one line
    /// </summary>
    /// <param name="value">The unknown target value</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow("0")]
    [DataRow("2")]
    [DataRow("4")]
    [DataRow("-1")]
    [DataRow("abc")]
    [DataRow("3.0")]
    public void ObservabilitySettingsReadUnknownTargetDisablesAndReports(string value)
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, value), (TracesVariable, ValidEndpoint));

        var lines = GetLines(errorOutput);

        Assert.AreEqual(TracingTarget.NotSet, settings.Target, $"The target value '{value}' must give NotSet!");
        Assert.IsFalse(settings.IsEnabled, "An unknown target must not enable OpenTelemetry!");
        Assert.HasCount(1, lines, "Exactly one line must be reported!");
        Assert.AreEqual("Observability: F1SERVER_OTLP_TARGET must be 1 (console) or 3 (OpenTelemetry), OpenTelemetry stays off", lines[0], "The reported line must be the fixed text!");
    }

    /// <summary>
    /// An unset or blank target gives NotSet without a line
    /// </summary>
    /// <param name="value">The blank target value</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("  ")]
    public void ObservabilitySettingsReadMissingTargetDisablesWithoutReport(string? value)
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, value), (TracesVariable, ValidEndpoint));

        Assert.AreEqual(TracingTarget.NotSet, settings.Target, "A missing target must give NotSet!");
        Assert.IsFalse(settings.IsEnabled, "A missing target must not enable OpenTelemetry!");
        Assert.IsEmpty(errorOutput.ToString(), "A missing target must write no line!");
    }

    /// <summary>
    /// A known target without any endpoint is not enabled
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void ObservabilitySettingsIsEnabledWithoutEndpointReturnsFalse()
    {
        var errorOutput = new StringWriter();

        var settings = ReadSettings(errorOutput, (TargetVariable, "3"));

        Assert.AreEqual(TracingTarget.OpenTelemetry, settings.Target, "The target must be read!");
        Assert.IsFalse(settings.IsEnabled, "Without an endpoint OpenTelemetry must not be enabled!");
    }

    #endregion // Test methods
}