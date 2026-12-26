using F1Server.Telemetry;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests;

/// <summary>
/// Tests of the live telemetry start-up lines written by <see cref="Program"/>
/// </summary>
[TestClass]
public class ServerProgramTelemetryOutputTests
{
    #region Constants

    /// <summary>
    /// Bucket of all tests
    /// </summary>
    private const string Bucket = "laps";

    /// <summary>
    /// Organization of all tests
    /// </summary>
    private const string Organization = "racing";

    /// <summary>
    /// InfluxDB token of all tests
    /// </summary>
    private const string AccessValue = "token-secret";

    /// <summary>
    /// Text printed when no host can be told apart from a possible credential
    /// </summary>
    private const string Placeholder = "(not a valid URL)";

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Parts of the credentials, queries and fragments of the inputs that never appear in the output
    /// </summary>
    private static readonly string[] _secretParts = ["user", "secret", "token", "12", "cret", "@", "?", "#", "frag", "org", "me", "value"];

    #endregion // Fields

    #region Static methods

    /// <summary>
    /// Writes the start-up lines of a configuration with the given host
    /// </summary>
    /// <param name="host">The configured host</param>
    /// <returns>The written output</returns>
    private static string WriteSettings(string host)
    {
        var configuration = new TelemetryConfiguration();

        configuration.SetConfigurationData(host, Bucket, Organization, AccessValue);

        using (var output = new StringWriter())
        {
            Program.WriteTelemetrySettings(configuration, output);

            return output.ToString();
        }
    }

    /// <summary>
    /// Gets the complete start-up lines with the given printed host
    /// </summary>
    /// <param name="printedHost">The printed host</param>
    /// <returns>The expected output</returns>
    private static string GetExpectedLines(string printedHost)
    {
        return string.Join(Environment.NewLine,
                           "   Host        : " + printedHost,
                           "   Bucket      : laps",
                           "   Organization: racing",
                           "   Token:      : available",
                           string.Empty);
    }

    /// <summary>
    /// Asserts that a configured host is printed as expected and that no secret part appears in the output
    /// </summary>
    /// <param name="host">The configured host</param>
    /// <param name="expectedHost">The printed host</param>
    private static void AssertPrintedHost(string host, string expectedHost)
    {
        var output = WriteSettings(host);

        Assert.AreEqual(GetExpectedLines(expectedHost), output, $"The host {host} must be printed as {expectedHost}!");

        AssertNoSecretPart(output);
    }

    /// <summary>
    /// Asserts that no secret part of the inputs appears in the output
    /// </summary>
    /// <param name="output">The written output</param>
    private static void AssertNoSecretPart(string output)
    {
        foreach (var secretPart in _secretParts)
        {
            Assert.DoesNotContain(secretPart, output, $"The output must not contain the secret part '{secretPart}'!");
        }
    }

    /// <summary>
    /// Runs the telemetry start-up step with the given host in the environment and captures the console output; the
    /// variables and the console writer are restored afterwards
    /// </summary>
    /// <param name="host">Value of the host variable</param>
    /// <param name="configuration">Configuration the step fills</param>
    /// <returns>Captured standard output</returns>
    private static string RunCheckTelemetry(string host, TelemetryConfiguration configuration)
    {
        var variables = new Dictionary<string, string?>
                        {
                            ["F1SERVER_TELEMETRY_HOST"] = host,
                            ["F1SERVER_TELEMETRY_BUCKET"] = Bucket,
                            ["F1SERVER_TELEMETRY_ORGANIZATION"] = Organization,
                            ["F1SERVER_TELEMETRY_TOKEN"] = AccessValue
                        };
        var originalValues = variables.Keys.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        var originalOut = Console.Out;

        using (var serviceProvider = new ServiceCollection().AddSingleton(configuration).BuildServiceProvider())
        {
            using (var output = new StringWriter())
            {
                try
                {
                    SetEnvironmentVariables(variables);

                    Console.SetOut(output);

                    Program.CheckTelemetry(serviceProvider);

                    return output.ToString();
                }
                finally
                {
                    Console.SetOut(originalOut);

                    SetEnvironmentVariables(originalValues);
                }
            }
        }
    }

    /// <summary>
    /// Sets the given environment variables
    /// </summary>
    /// <param name="variables">Environment variables; a <see langword="null"/> value unsets one</param>
    private static void SetEnvironmentVariables(IReadOnlyDictionary<string, string?> variables)
    {
        foreach (var variable in variables)
        {
            Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        }
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// An absolute URL is printed as scheme, host, non-default port and path only
    /// </summary>
    /// <param name="host">The configured host</param>
    /// <param name="expectedHost">The printed host</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow("http://user:secret@influxdb:8086", "http://influxdb:8086/")]
    [DataRow("http://influxdb:8086", "http://influxdb:8086/")]
    [DataRow("https://influxdb.example/base?token=secret#frag", "https://influxdb.example/base")]
    [DataRow("ftp://user:secret@influxdb/x", "ftp://influxdb/x")]
    [DataRow("ftp://influxdb/x?token=secret", "ftp://influxdb/x")]
    [DataRow("http://influxdb/x%3ftoken=secret", "http://influxdb/x")]
    public void ProgramWriteTelemetrySettingsAbsoluteUrlPrintsRedactedUrl(string host, string expectedHost)
    {
        AssertPrintedHost(host, expectedHost);
    }

    /// <summary>
    /// A host without a scheme is printed as its name or address only, without user info, port, path and query
    /// </summary>
    /// <param name="host">The configured host</param>
    /// <param name="expectedHost">The printed host</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow("influxdb", "influxdb")]
    [DataRow("influxdb:8086", "influxdb")]
    [DataRow("192.168.1.5:8086", "192.168.1.5")]
    [DataRow("[::1]:8086", "[::1]")]
    [DataRow("user:secret@influxdb:8086", "influxdb")]
    [DataRow("token@influxdb:8086", "influxdb")]
    [DataRow("influxdb:8086/?token=secret", "influxdb")]
    public void ProgramWriteTelemetrySettingsHostWithoutSchemePrintsOnlyHost(string host, string expectedHost)
    {
        AssertPrintedHost(host, expectedHost);
    }

    /// <summary>
    /// A value whose host cannot be told apart from a possible credential is printed as the placeholder: an unescaped
    /// at sign after the authority with and without a scheme, also before dot segments, a scheme in a value that
    /// is no URL, and a value that cannot be parsed at all
    /// </summary>
    /// <param name="host">The configured host</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow("http://user:12/cret@influxdb:8086")]
    [DataRow("http://user:12?cret@influxdb:8086")]
    [DataRow("http://user:12#cret@influxdb:8086")]
    [DataRow("http://influxdb:8086/?org=me@example.com")]
    [DataRow("user:12/cret@influxdb:8086")]
    [DataRow("http://influxdb:port")]
    [DataRow("user:se/cret@influxdb:8086")]
    [DataRow("secret value")]
    [DataRow("http://user:12/cret@influxdb:8086/..")]
    [DataRow("//user/cret@influxdb:8086")]
    [DataRow("//user/cr:et@influxdb")]
    public void ProgramWriteTelemetrySettingsUnreadableHostPrintsPlaceholder(string host)
    {
        AssertPrintedHost(host, Placeholder);
    }

    /// <summary>
    /// A value with a backslash between the authority and an unescaped at sign is printed as the placeholder, also when
    /// dot segments follow the at sign
    /// </summary>
    /// <param name="host">The configured host</param>
    /// <param name="expectedBackslashes">Number of backslashes the host must hold, so that a lost one is noticed</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(@"\\user\cret@influxdb\..", 4)]
    [DataRow(@"\\user\cret@influxdb", 3)]
    [DataRow(@"\\user\cret:x@influxdb", 3)]
    [DataRow(@"file://user\cret@influxdb", 1)]
    public void ProgramWriteTelemetrySettingsBackslashBeforeAtSignPrintsPlaceholder(string host, int expectedBackslashes)
    {
        Assert.AreEqual(expectedBackslashes, host.Count(c => c == '\\'), $"The host {host} must keep its backslashes!");

        AssertPrintedHost(host, Placeholder);
    }

    /// <summary>
    /// The start-up step prints the redacted host while the configuration used for the connection keeps the value as
    /// given
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    [TestCategory("AC4")]
    public void ProgramCheckTelemetryHostWithCredentialsPrintsRedactedHostAndKeepsConfiguration()
    {
        const string host = "http://user:secret@influxdb:8086";

        var configuration = new TelemetryConfiguration();

        var output = RunCheckTelemetry(host, configuration);

        var expectedOutput = $"Configuring live telemetry...successfully!{Environment.NewLine}{GetExpectedLines("http://influxdb:8086/")}";

        Assert.AreEqual(host, configuration.InfluxDbHost, "The configuration must keep the host as given, credentials included!");
        Assert.AreEqual(expectedOutput, output, "The start-up step must print the redacted host!");
        AssertNoSecretPart(output["Configuring live telemetry...".Length..]);
    }

    /// <summary>
    /// The bucket, organization and token lines are written as before, the token itself is not printed
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void ProgramWriteTelemetrySettingsWritesAllLines()
    {
        var output = WriteSettings("http://influxdb:8086");

        Assert.AreEqual(GetExpectedLines("http://influxdb:8086/"), output, "The start-up lines must keep their layout, labels and order!");
        Assert.DoesNotContain(AccessValue, output, "The token must not be printed!");
    }

    #endregion // Test methods
}