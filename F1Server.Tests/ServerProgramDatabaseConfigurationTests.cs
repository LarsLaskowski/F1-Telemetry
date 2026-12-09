using F1Server.Data;
using F1Server.Observability;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace F1Server.Tests;

/// <summary>
/// Tests of the database and web configuration checks and of the database start-up failure handling in
/// <see cref="Program"/>
/// </summary>
[TestClass]
public class ServerProgramDatabaseConfigurationTests
{
    #region Constants

    /// <summary>
    /// Name of the environment variable holding the database host
    /// </summary>
    private const string HostVariable = "F1SERVER_DB_HOST";

    /// <summary>
    /// Name of the environment variable holding the database name
    /// </summary>
    private const string NameVariable = "F1SERVER_DB_NAME";

    /// <summary>
    /// Name of the environment variable activating the web interface
    /// </summary>
    private const string WebVariable = "F1SERVER_WEB";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Runs an action with the given environment variables and captures its console output; the environment
    /// variables and the console writers are restored afterwards
    /// </summary>
    /// <typeparam name="T">Result type of the action</typeparam>
    /// <param name="variables">Environment variables set while the action runs; a <see langword="null"/> value unsets one</param>
    /// <param name="action">Action to run</param>
    /// <param name="output">Captured standard output</param>
    /// <param name="errorOutput">Captured standard error output</param>
    /// <returns>Result of the action</returns>
    private static T RunWithEnvironment<T>(IReadOnlyDictionary<string, string?> variables, Func<T> action, out string output, out string errorOutput)
    {
        var originalValues = variables.Keys.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        var originalOut = Console.Out;
        var originalError = Console.Error;

        try
        {
            using (var outWriter = new StringWriter())
            {
                using (var errorWriter = new StringWriter())
                {
                    SetEnvironmentVariables(variables);

                    Console.SetOut(outWriter);
                    Console.SetError(errorWriter);

                    var result = action();

                    output = outWriter.ToString();
                    errorOutput = errorWriter.ToString();

                    return result;
                }
            }
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);

            SetEnvironmentVariables(originalValues);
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

    /// <summary>
    /// Creates the database environment variables of a test
    /// </summary>
    /// <param name="host">Database host</param>
    /// <param name="name">Database name</param>
    /// <returns>Environment variables</returns>
    private static Dictionary<string, string?> CreateDatabaseVariables(string? host, string? name)
    {
        return new Dictionary<string, string?>
               {
                   [HostVariable] = host,
                   [NameVariable] = name,
                   ["F1SERVER_DB_USER"] = null,
                   ["F1SERVER_DB_PASSWORD"] = null
               };
    }

    /// <summary>
    /// Creates a service provider holding the observability configuration and the application data as instances,
    /// as the program registers them
    /// </summary>
    /// <param name="applicationData">Application data registered in the provider</param>
    /// <returns>Service provider</returns>
    private static ServiceProvider CreateServiceProvider(F1ServerApplicationData applicationData)
    {
        var services = new ServiceCollection();

        services.AddSingleton(applicationData);
        services.AddSingleton(new ObservabilityConfiguration());

        return services.BuildServiceProvider();
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that the start-up failure writes the header line and the unchanged error text to standard error
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void ProgramWriteDatabaseStartupFailureWritesHeaderAndError()
    {
        var lastError = $"F1Server.Core.Exceptions.DbException: Connection failed{Environment.NewLine}   at F1Server.Db.Entity.F1ServerDbContext.BuildOptions()";

        RunWithEnvironment(new Dictionary<string, string?>(),
                           () =>
                           {
                               Program.WriteDatabaseStartupFailure(lastError);

                               return true;
                           },
                           out var output,
                           out var errorOutput);

        Assert.AreEqual($"Database start-up failed, the service stops:{Environment.NewLine}{lastError}{Environment.NewLine}", errorOutput, "The header line and the unchanged error text must be written to standard error!");
        Assert.AreEqual(string.Empty, output, "Nothing may be written to standard output!");
    }

    /// <summary>
    /// Test to verify that host and name together are reported as a complete database configuration
    /// </summary>
    [TestMethod]
    [TestCategory("AC7")]
    public void ProgramCheckDatabaseConfigurationHostAndNameReturnsConfigured()
    {
        var state = RunWithEnvironment(CreateDatabaseVariables("db", "f1telemetry"), Program.CheckDatabaseConfiguration, out var output, out var errorOutput);

        var expectedOutput = string.Join(Environment.NewLine,
                                         "Database information found:",
                                         "   Database host: db",
                                         "   Database name: f1telemetry",
                                         "   Database user not exists!",
                                         "   Database user password not exists!",
                                         string.Empty);

        Assert.AreEqual(DatabaseConfigurationState.Configured, state, "Host and name must form a complete database configuration!");
        Assert.AreEqual(expectedOutput, output, "The database report lines must be written as before!");
        Assert.AreEqual(string.Empty, errorOutput, "A complete configuration must not write to standard error!");
    }

    /// <summary>
    /// Test to verify that neither host nor name is reported as a missing database configuration
    /// </summary>
    /// <param name="host">Database host</param>
    /// <param name="name">Database name</param>
    [TestMethod]
    [TestCategory("AC7")]
    [DataRow(null, null)]
    [DataRow(" ", " ")]
    public void ProgramCheckDatabaseConfigurationNothingSetReturnsNotConfigured(string? host, string? name)
    {
        var state = RunWithEnvironment(CreateDatabaseVariables(host, name), Program.CheckDatabaseConfiguration, out var output, out var errorOutput);

        Assert.AreEqual(DatabaseConfigurationState.NotConfigured, state, "Without host and name no database is configured!");
        Assert.AreEqual($"   Database information not exists!{Environment.NewLine}", output, "The missing database information must be reported!");
        Assert.AreEqual(string.Empty, errorOutput, "A missing configuration must not write to standard error!");
    }

    /// <summary>
    /// Test to verify that only one of host and name is reported as an incomplete database configuration naming the
    /// missing variable on standard error
    /// </summary>
    /// <param name="host">Database host</param>
    /// <param name="name">Database name</param>
    /// <param name="missingVariable">Name of the missing environment variable</param>
    [TestMethod]
    [TestCategory("AC7")]
    [DataRow("db", null, NameVariable)]
    [DataRow("db", " ", NameVariable)]
    [DataRow(null, "f1telemetry", HostVariable)]
    [DataRow(" ", "f1telemetry", HostVariable)]
    public void ProgramCheckDatabaseConfigurationOnlyOneSetReturnsIncomplete(string? host, string? name, string missingVariable)
    {
        var state = RunWithEnvironment(CreateDatabaseVariables(host, name), Program.CheckDatabaseConfiguration, out var output, out var errorOutput);

        Assert.AreEqual(DatabaseConfigurationState.Incomplete, state, "Only one of host and name must be an incomplete configuration!");
        Assert.AreEqual($"Database configuration incomplete, the service stops: {missingVariable} is not set{Environment.NewLine}", errorOutput, "The missing variable must be named on standard error!");
        Assert.AreEqual(string.Empty, output, "An incomplete configuration must not write to standard output!");
    }

    /// <summary>
    /// Test to verify that the program ends with exit code 1 for an incomplete database configuration
    /// </summary>
    [TestMethod]
    [TestCategory("AC7")]
    public void ProgramMainIncompleteDatabaseConfigurationReturnsOne()
    {
        var exitCode = RunWithEnvironment(CreateDatabaseVariables("db", null), () => Program.Main([]), out _, out var errorOutput);

        Assert.AreEqual(1, exitCode, $"An incomplete database configuration must end the program with exit code 1: {errorOutput}");
    }

    /// <summary>
    /// Test to verify that the web interface is activated with a database and <c>F1SERVER_WEB</c> set to true
    /// </summary>
    /// <param name="webValue">Value of <c>F1SERVER_WEB</c></param>
    [TestMethod]
    [TestCategory("AC8")]
    [DataRow("true")]
    [DataRow("TRUE")]
    public void ProgramCheckWebConfigurationWithDatabaseActivatesWeb(string webValue)
    {
        var variables = new Dictionary<string, string?>
                        {
                            [WebVariable] = webValue
                        };

        var activateWeb = RunWithEnvironment(variables, () => Program.CheckWebConfiguration(true), out var output, out _);

        Assert.IsTrue(activateWeb, "The web interface must be activated with a database!");
        Assert.AreEqual($"   Activating web interface{Environment.NewLine}", output, "The activation must be reported!");
    }

    /// <summary>
    /// Test to verify that the web interface is not activated without a database and the reason is written
    /// </summary>
    [TestMethod]
    [TestCategory("AC8")]
    public void ProgramCheckWebConfigurationWithoutDatabaseWritesReason()
    {
        var variables = new Dictionary<string, string?>
                        {
                            [WebVariable] = "true"
                        };

        var activateWeb = RunWithEnvironment(variables, () => Program.CheckWebConfiguration(false), out var output, out _);

        Assert.IsFalse(activateWeb, "The web interface must not be activated without a database!");
        Assert.AreEqual($"   No web interface: F1SERVER_WEB needs F1SERVER_DB_HOST and F1SERVER_DB_NAME{Environment.NewLine}", output, "The reason for the missing web interface must be written!");
    }

    /// <summary>
    /// Test to verify that the web interface is not activated while <c>F1SERVER_WEB</c> is not true
    /// </summary>
    /// <param name="webValue">Value of <c>F1SERVER_WEB</c></param>
    /// <param name="hasDatabase">Whether a database is configured</param>
    [TestMethod]
    [TestCategory("AC8")]
    [DataRow(null, true)]
    [DataRow("false", true)]
    [DataRow("yes", true)]
    [DataRow(null, false)]
    [DataRow("false", false)]
    public void ProgramCheckWebConfigurationNotEnabledReturnsFalse(string? webValue, bool hasDatabase)
    {
        var variables = new Dictionary<string, string?>
                        {
                            [WebVariable] = webValue
                        };

        var activateWeb = RunWithEnvironment(variables, () => Program.CheckWebConfiguration(hasDatabase), out var output, out _);

        Assert.IsFalse(activateWeb, $"The web interface must not be activated with F1SERVER_WEB '{webValue}'!");
        Assert.AreEqual($"   No web interface{Environment.NewLine}", output, "The missing web interface must be reported!");
    }

    /// <summary>
    /// Test to verify that shutting down the observability disposes the logger factory of the application data
    /// </summary>
    [TestMethod]
    [TestCategory("AC10")]
    public void ProgramShutdownObservabilityDisposesLoggerFactory()
    {
        var loggerFactory = LoggerFactory.Create(_ =>
                                                 {
                                                 });
        var applicationData = new F1ServerApplicationData
                              {
                                  LoggerFactory = loggerFactory
                              };

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            Program.ShutdownObservability(serviceProvider);
        }

        Assert.ThrowsExactly<ObjectDisposedException>(() => loggerFactory.CreateLogger("Probe"), "The logger factory must be disposed!");
    }

    /// <summary>
    /// Test to verify that shutting down the observability without a logger factory does not fail
    /// </summary>
    [TestMethod]
    [TestCategory("AC10")]
    public void ProgramShutdownObservabilityWithoutLoggerFactoryDoesNotThrow()
    {
        var applicationData = new F1ServerApplicationData();

        using (var serviceProvider = CreateServiceProvider(applicationData))
        {
            Program.ShutdownObservability(serviceProvider);
        }

        Assert.IsNull(applicationData.LoggerFactory, "Without a logger factory none may be set by the shutdown!");
    }

    #endregion // Methods
}