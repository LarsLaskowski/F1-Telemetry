using F1Server.Observability;

namespace F1Server.Tests;

/// <summary>
/// Tests of the observability start-up lines written by <see cref="Program"/>
/// </summary>
[TestClass]
public class ServerProgramObservabilityOutputTests
{
    #region Constants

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
    /// Name of the variable holding the target
    /// </summary>
    private const string TargetVariable = "F1SERVER_OTLP_TARGET";

    /// <summary>
    /// Value of the target variable selecting OpenTelemetry
    /// </summary>
    private const string OpenTelemetryTarget = "3";

    /// <summary>
    /// Text printed when an endpoint may hold a credential outside its user info
    /// </summary>
    private const string Placeholder = "(not a valid URL)";

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Parts of a credential, query or fragment of the AC1 inputs that never appear in the output, in their given,
    /// escaped and decoded forms
    /// </summary>
    private static readonly string[] _secretParts = ["secret", "pw", "user", "token", "us%65r", "s%40cret", "s@cret", "@", "api_key", "frag", "?", "#", "12", "cret", "me@"];

    #endregion // Fields

    #region Static methods

    /// <summary>
    /// Reads the settings from the given variables and writes their start-up lines
    /// </summary>
    /// <param name="variables">Variable names and values, a variable not listed is not set</param>
    /// <returns>The written output</returns>
    private static string WriteSettings(params (string Name, string? Value)[] variables)
    {
        var values = variables.ToDictionary(v => v.Name, v => v.Value);

        using (var errorOutput = new StringWriter())
        {
            var settings = ObservabilitySettings.Read(name => values.GetValueOrDefault(name), errorOutput);

            Assert.AreEqual(string.Empty, errorOutput.ToString(), "The settings must be read without an error line");

            using (var output = new StringWriter())
            {
                Program.WriteObservabilitySettings(settings, output);

                return output.ToString();
            }
        }
    }

    /// <summary>
    /// Splits the output into its lines, keeping trailing spaces; the line break after the last line ends no line
    /// </summary>
    /// <param name="output">The written output</param>
    /// <returns>The written lines</returns>
    private static string[] GetLines(string output)
    {
        var lines = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        return lines.Length > 0 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    /// <summary>
    /// Asserts that an endpoint configured for all three signals is printed as expected in the five start-up lines
    /// </summary>
    /// <param name="endpoint">The configured endpoint of all three signals</param>
    /// <param name="expectedEndpoint">The printed endpoint</param>
    /// <returns>The written output</returns>
    private static string AssertPrintedEndpoint(string endpoint, string expectedEndpoint)
    {
        var output = WriteSettings((TargetVariable, OpenTelemetryTarget),
                                   (TracesVariable, endpoint),
                                   (MetricsVariable, endpoint),
                                   (LoggingVariable, endpoint));

        string[] expectedLines = [
                                     "Observability enabled:",
                                     "   Target          : OpenTelemetry",
                                     "   Traces endpoint : " + expectedEndpoint,
                                     "   Metrics endpoint: " + expectedEndpoint,
                                     "   Logging endpoint: " + expectedEndpoint
                                 ];

        Assert.AreSequenceEqual(expectedLines, GetLines(output), $"The endpoint {endpoint} must be printed as {expectedEndpoint} for every signal");

        return output;
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// An endpoint with user info, a query or a fragment is printed as scheme, host, port and path only, for all three
    /// signals, and no part of the credential, query or fragment appears anywhere in the output
    /// </summary>
    /// <param name="endpoint">The configured endpoint of all three signals</param>
    /// <param name="expectedEndpoint">The printed endpoint</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow("http://user:secret@otel:4317", "http://otel:4317/")]
    [DataRow("http://token@otel:4317", "http://otel:4317/")]
    [DataRow("http://us%65r:s%40cret@otel:4317", "http://otel:4317/")]
    [DataRow("http://otel:4317/?api_key=secret#frag", "http://otel:4317/")]
    [DataRow("https://user:pw@otel.example:4318/v1/traces?x=secret", "https://otel.example:4318/v1/traces")]
    public void ProgramWriteObservabilitySettingsEndpointWithCredentialsPrintsRedactedEndpoint(string endpoint, string expectedEndpoint)
    {
        var output = WriteSettings((TargetVariable, OpenTelemetryTarget),
                                   (TracesVariable, endpoint),
                                   (MetricsVariable, endpoint),
                                   (LoggingVariable, endpoint));

        string[] expectedLines = [
                                     "Observability enabled:",
                                     "   Target          : OpenTelemetry",
                                     "   Traces endpoint : " + expectedEndpoint,
                                     "   Metrics endpoint: " + expectedEndpoint,
                                     "   Logging endpoint: " + expectedEndpoint
                                 ];

        Assert.AreSequenceEqual(expectedLines, GetLines(output), $"The endpoint {endpoint} must be printed as {expectedEndpoint} for every signal");

        foreach (var secretPart in _secretParts)
        {
            Assert.DoesNotContain(secretPart, output, $"The output for {endpoint} must not contain '{secretPart}'");
        }
    }

    /// <summary>
    /// An endpoint without user info, query or fragment is printed as before, and an unset endpoint keeps its empty
    /// value after the label
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void ProgramWriteObservabilitySettingsPlainEndpointPrintsUnchangedLines()
    {
        var output = WriteSettings((TargetVariable, OpenTelemetryTarget),
                                   (TracesVariable, "http://otel-collector:4317"));

        string[] expectedLines = [
                                     "Observability enabled:",
                                     "   Target          : OpenTelemetry",
                                     "   Traces endpoint : http://otel-collector:4317/",
                                     "   Metrics endpoint: ",
                                     "   Logging endpoint: "
                                 ];

        Assert.AreSequenceEqual(expectedLines, GetLines(output), "The start-up lines of a plain endpoint must be unchanged");
    }

    /// <summary>
    /// An endpoint with an unescaped at sign after the authority is printed as the placeholder for all three signals,
    /// also when dot segments follow the at sign, and no part of the value appears anywhere in the output
    /// </summary>
    /// <param name="endpoint">The configured endpoint of all three signals</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow("http://user:12/cret@otel:4317")]
    [DataRow("http://user:12?cret@otel:4317")]
    [DataRow("http://user:12#cret@otel:4317")]
    [DataRow("https://us/er:12@otel:4317")]
    [DataRow("http://otel:4317/?u=me@example.com")]
    [DataRow("http://user:12/cret@otel:4317/..")]
    [DataRow("http://user:12/cret@otel:4317/a/%2e%2e/..")]
    public void ProgramWriteObservabilitySettingsAtSignAfterAuthorityPrintsPlaceholder(string endpoint)
    {
        var output = AssertPrintedEndpoint(endpoint, Placeholder);

        foreach (var secretPart in _secretParts)
        {
            Assert.DoesNotContain(secretPart, output, $"The output for {endpoint} must not contain '{secretPart}'");
        }
    }

    /// <summary>
    /// An endpoint without an unescaped at sign after the authority is printed as scheme, host, port and path, also with
    /// an escaped at sign, dot segments, backslashes, an upper-case scheme or a leading blank
    /// </summary>
    /// <param name="endpoint">The configured endpoint of all three signals</param>
    /// <param name="expectedEndpoint">The printed endpoint</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow("http://otel:4317/a%40b", "http://otel:4317/a%40b")]
    [DataRow("http://otel:4317/a/../b", "http://otel:4317/b")]
    [DataRow(@"http:\\user:secret@otel:4317", "http://otel:4317/")]
    [DataRow(@"http:\/user:secret@otel:4317", "http://otel:4317/")]
    [DataRow("HTTP://user:secret@otel:4317", "http://otel:4317/")]
    [DataRow(" http://user:secret@otel:4317", "http://otel:4317/")]
    public void ProgramWriteObservabilitySettingsEndpointWithoutAtSignAfterAuthorityPrintsEndpoint(string endpoint, string expectedEndpoint)
    {
        AssertPrintedEndpoint(endpoint, expectedEndpoint);
    }

    #endregion // Test methods
}