using F1Server.Core.Exceptions;
using F1Server.Db.Entity;

using MySqlConnector;

using Npgsql;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Tests of the connection configuration in <see cref="F1ServerDbContext"/>
/// </summary>
[TestClass]
public class F1ServerDbContextTests
{
    #region Constants

    /// <summary>
    /// Message of the exception thrown when the MariaDB / MySQL server version cannot be read
    /// </summary>
    private const string MariaDbVersionUnreadable = "The MariaDB / MySQL server version could not be read";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Builds the context options with the given database environment variables and restores the variables afterwards;
    /// the context pool of <see cref="RepositoryFactory"/> stays untouched, only options are built
    /// </summary>
    /// <param name="databaseType">Value of <c>F1SERVER_DATABASE_TYPE</c></param>
    /// <param name="host">Value of <c>F1SERVER_DB_HOST</c></param>
    private static void BuildOptionsWithEnvironment(string databaseType, string host)
    {
        string[] names = ["F1SERVER_DATABASE_TYPE", "F1SERVER_DB_HOST", "F1SERVER_DB_NAME"];
        var originalValues = names.Select(Environment.GetEnvironmentVariable)
                                  .ToArray();

        try
        {
            Environment.SetEnvironmentVariable("F1SERVER_DATABASE_TYPE", databaseType);
            Environment.SetEnvironmentVariable("F1SERVER_DB_HOST", host);
            Environment.SetEnvironmentVariable("F1SERVER_DB_NAME", "f1telemetrytest");

            F1ServerDbContext.BuildOptions(null);
        }
        finally
        {
            Environment.SetEnvironmentVariable(names[0], originalValues[0] ?? "99");
            Environment.SetEnvironmentVariable(names[1], originalValues[1]);
            Environment.SetEnvironmentVariable(names[2], originalValues[2]);
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that a PostgreSQL host without port is used together with the default port instead of localhost
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void F1ServerDbContextBuildOptionsPostgreSqlHostWithoutPortUsesHostAndDefaultPort()
    {
        BuildOptionsWithEnvironment("3", "127.0.0.2");

        var connectionString = new NpgsqlConnectionStringBuilder(F1ServerDbContext.ConnectionString);

        Assert.AreEqual("127.0.0.2", connectionString.Host, $"The configured host must reach the connection string: {F1ServerDbContext.ConnectionString}");
        Assert.AreEqual(5432, connectionString.Port, $"A host without port must use the PostgreSQL default port: {F1ServerDbContext.ConnectionString}");
    }

    /// <summary>
    /// Test to verify that a configured server address is split into host and port with the given default port
    /// </summary>
    /// <param name="server">Configured server address</param>
    /// <param name="defaultPort">Default port of the provider</param>
    /// <param name="expectedHost">Expected host</param>
    /// <param name="expectedPort">Expected port</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow("db", 3306u, "db", 3306u)]
    [DataRow("db:6543", 3306u, "db", 6543u)]
    [DataRow("db:abc", 3306u, "db", 3306u)]
    [DataRow("db:", 3306u, "db", 3306u)]
    [DataRow(" ", 3306u, "localhost", 3306u)]
    [DataRow("db", 5432u, "db", 5432u)]
    [DataRow("db:6543", 5432u, "db", 6543u)]
    [DataRow("db:abc", 5432u, "db", 5432u)]
    [DataRow("db:", 5432u, "db", 5432u)]
    [DataRow(" ", 5432u, "localhost", 5432u)]
    public void F1ServerDbContextSplitServerAddressReturnsHostAndPort(string server, uint defaultPort, string expectedHost, uint expectedPort)
    {
        var (host, port) = F1ServerDbContext.SplitServerAddress(server, defaultPort);

        Assert.AreEqual(expectedHost, host, $"Unexpected host for the server address '{server}'!");
        Assert.AreEqual(expectedPort, port, $"Unexpected port for the server address '{server}' with the default port {defaultPort}!");
    }

    /// <summary>
    /// Test to verify that an unreachable MariaDB / MySQL server ends the option building with a database exception
    /// carrying the connection error instead of passing no server version on
    /// </summary>
    [TestMethod]
    [TestCategory("AC3")]
    public void F1ServerDbContextBuildOptionsMariaDbUnreachableThrowsDbException()
    {
        var exception = Assert.ThrowsExactly<DbException>(() => BuildOptionsWithEnvironment("1", "127.0.0.1:1"), "An unreachable MariaDB / MySQL server must end the option building!");

        Assert.AreEqual(MariaDbVersionUnreadable, exception.Message, "The exception must name the unreadable server version!");
        Assert.IsInstanceOfType<MySqlException>(exception.InnerException, "The connection error must be kept as inner exception!");
    }

    #endregion // Methods
}