using F1Server.Core.Exceptions;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Tables;

using Microsoft.EntityFrameworkCore;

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
    /// Splits the server address and asserts host and port
    /// </summary>
    /// <param name="server">Configured server address</param>
    /// <param name="defaultPort">Default port of the provider</param>
    /// <param name="expectedHost">Expected host</param>
    /// <param name="expectedPort">Expected port</param>
    private static void AssertSplit(string server, uint defaultPort, string expectedHost, uint expectedPort)
    {
        var (host, port) = F1ServerDbContext.SplitServerAddress(server, defaultPort);

        Assert.AreEqual(expectedHost, host, $"Unexpected host for the server address '{server}'!");
        Assert.AreEqual(expectedPort, port, $"Unexpected port for the server address '{server}' with the default port {defaultPort}!");
    }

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
    [DataRow("192.0.2.1:5432", 3306u, "192.0.2.1", 5432u)]
    [DataRow("192.0.2.1:5432", 5432u, "192.0.2.1", 5432u)]
    public void F1ServerDbContextSplitServerAddressReturnsHostAndPort(string server, uint defaultPort, string expectedHost, uint expectedPort)
    {
        AssertSplit(server, defaultPort, expectedHost, expectedPort);
    }

    /// <summary>
    /// Test to verify that a value that is no IPv6 form is split at its first colon, with the default port
    /// </summary>
    /// <param name="server">Configured server address</param>
    /// <param name="defaultPort">Default port of the provider</param>
    /// <param name="expectedHost">Expected host</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow("[::1", 3306u, "[")]
    [DataRow("[::1]x", 3306u, "[")]
    [DataRow("[::1]5432", 3306u, "[")]
    [DataRow("[::1]]", 3306u, "[")]
    [DataRow("[::1]x,127.0.0.1:5433", 3306u, "[")]
    [DataRow("[db:7]:5432", 3306u, "[db")]
    [DataRow("db:5432,other:5433", 3306u, "db")]
    [DataRow("fe80::1%eth0,127.0.0.1", 3306u, "fe80")]
    [DataRow("[::1", 5432u, "[")]
    [DataRow("[::1]x", 5432u, "[")]
    [DataRow("[::1]5432", 5432u, "[")]
    [DataRow("[::1]]", 5432u, "[")]
    [DataRow("[::1]x,127.0.0.1:5433", 5432u, "[")]
    [DataRow("[db:7]:5432", 5432u, "[db")]
    [DataRow("db:5432,other:5433", 5432u, "db")]
    [DataRow("fe80::1%eth0,127.0.0.1", 5432u, "fe80")]
    public void F1ServerDbContextSplitServerAddressNoIpv6FormSplitsAtFirstColon(string server, uint defaultPort, string expectedHost)
    {
        AssertSplit(server, defaultPort, expectedHost, defaultPort);
    }

    /// <summary>
    /// Test to verify that an IPv6 address without brackets is returned unchanged as host with the default port
    /// </summary>
    /// <param name="server">Configured server address</param>
    /// <param name="defaultPort">Default port of the provider</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow("::1", 3306u)]
    [DataRow("fe80::1", 3306u)]
    [DataRow("2001:db8::10", 3306u)]
    [DataRow("::ffff:192.0.2.1", 3306u)]
    [DataRow("fe80::1%eth0", 3306u)]
    [DataRow("::1", 5432u)]
    [DataRow("fe80::1", 5432u)]
    [DataRow("2001:db8::10", 5432u)]
    [DataRow("::ffff:192.0.2.1", 5432u)]
    [DataRow("fe80::1%eth0", 5432u)]
    public void F1ServerDbContextSplitServerAddressIpv6WithoutBracketsKeepsValueAsHost(string server, uint defaultPort)
    {
        AssertSplit(server, defaultPort, server, defaultPort);
    }

    /// <summary>
    /// Test to verify that an IPv6 address in brackets, with or without port, is returned without the brackets
    /// </summary>
    /// <param name="server">Configured server address</param>
    /// <param name="defaultPort">Default port of the provider</param>
    /// <param name="expectedHost">Expected host</param>
    /// <param name="expectedPort">Expected port</param>
    [TestMethod]
    [TestCategory("AC5")]
    [DataRow("[::1]", 3306u, "::1", 3306u)]
    [DataRow("[::1]:", 3306u, "::1", 3306u)]
    [DataRow("[::1]:5432", 3306u, "::1", 5432u)]
    [DataRow("[2001:db8::10]:6543", 3306u, "2001:db8::10", 6543u)]
    [DataRow("[::1]:abc", 3306u, "::1", 3306u)]
    [DataRow("[fe80::1%eth0]:5432", 3306u, "fe80::1%eth0", 5432u)]
    [DataRow("[::1]", 5432u, "::1", 5432u)]
    [DataRow("[::1]:", 5432u, "::1", 5432u)]
    [DataRow("[::1]:5432", 5432u, "::1", 5432u)]
    [DataRow("[2001:db8::10]:6543", 5432u, "2001:db8::10", 6543u)]
    [DataRow("[::1]:abc", 5432u, "::1", 5432u)]
    [DataRow("[fe80::1%eth0]:5432", 5432u, "fe80::1%eth0", 5432u)]
    public void F1ServerDbContextSplitServerAddressBracketedIpv6ReturnsHostAndPort(string server, uint defaultPort, string expectedHost, uint expectedPort)
    {
        AssertSplit(server, defaultPort, expectedHost, expectedPort);
    }

    /// <summary>
    /// Test to verify that an empty host part gives localhost
    /// </summary>
    /// <param name="defaultPort">Default port of the provider</param>
    [TestMethod]
    [TestCategory("AC6")]
    [DataRow(3306u)]
    [DataRow(5432u)]
    public void F1ServerDbContextSplitServerAddressEmptyHostReturnsLocalhost(uint defaultPort)
    {
        AssertSplit(":5432", defaultPort, "localhost", 5432u);
    }

    /// <summary>
    /// Test to verify that a port outside 1 to 65535 gives the default port
    /// </summary>
    /// <param name="server">Configured server address</param>
    /// <param name="defaultPort">Default port of the provider</param>
    /// <param name="expectedHost">Expected host</param>
    [TestMethod]
    [TestCategory("AC7")]
    [DataRow("db:0", 3306u, "db")]
    [DataRow("db:65536", 3306u, "db")]
    [DataRow("db:4294967295", 3306u, "db")]
    [DataRow("[::1]:70000", 3306u, "::1")]
    [DataRow("db:0", 5432u, "db")]
    [DataRow("db:65536", 5432u, "db")]
    [DataRow("db:4294967295", 5432u, "db")]
    [DataRow("[::1]:70000", 5432u, "::1")]
    public void F1ServerDbContextSplitServerAddressPortOutOfRangeReturnsDefaultPort(string server, uint defaultPort, string expectedHost)
    {
        AssertSplit(server, defaultPort, expectedHost, defaultPort);
    }

    /// <summary>
    /// Test to verify that a bracketed IPv6 host with port reaches the PostgreSQL connection string without brackets
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void F1ServerDbContextBuildOptionsPostgreSqlBracketedIpv6HostUsesHostWithoutBrackets()
    {
        BuildOptionsWithEnvironment("3", "[::1]:1");

        var connectionString = new NpgsqlConnectionStringBuilder(F1ServerDbContext.ConnectionString);

        Assert.AreEqual("::1", connectionString.Host, $"The IPv6 host must reach the connection string without brackets: {F1ServerDbContext.ConnectionString}");
        Assert.AreEqual(1, connectionString.Port, $"The port after the brackets must reach the connection string: {F1ServerDbContext.ConnectionString}");
    }

    /// <summary>
    /// Test to verify that a bracketed IPv6 host with port reaches the MariaDB / MySQL connection string without
    /// brackets; the server is not reachable, so the option building ends with a database exception
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void F1ServerDbContextBuildOptionsMariaDbBracketedIpv6HostUsesHostWithoutBrackets()
    {
        Assert.ThrowsExactly<DbException>(() => BuildOptionsWithEnvironment("1", "[::1]:1"), "An unreachable MariaDB / MySQL server must end the option building!");

        var connectionString = new MySqlConnectionStringBuilder(F1ServerDbContext.ConnectionString);

        Assert.AreEqual("::1", connectionString.Server, $"The IPv6 host must reach the connection string without brackets: {F1ServerDbContext.ConnectionString}");
        Assert.AreEqual(1u, connectionString.Port, $"The port after the brackets must reach the connection string: {F1ServerDbContext.ConnectionString}");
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

    /// <summary>
    /// Test to verify that the foreign key of the track shape points cascades on delete in the model, so deleting a
    /// shape removes its points in the same statement
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void F1ServerDbContextTrackShapePointForeignKeyCascadesOnDelete()
    {
        var options = new DbContextOptionsBuilder<F1ServerDbContext>().UseInMemoryDatabase(nameof(F1ServerDbContextTrackShapePointForeignKeyCascadesOnDelete))
                                                                      .Options;

        using (var dbContext = new F1ServerDbContext(options))
        {
            var pointEntityType = dbContext.Model.FindEntityType(typeof(TrackShapePointEntity));

            Assert.IsNotNull(pointEntityType, "The track shape points must be part of the model!");

            var foreignKey = pointEntityType.GetForeignKeys()
                                            .Single(key => key.PrincipalEntityType.ClrType == typeof(TrackShapeEntity));

            Assert.AreEqual(DeleteBehavior.Cascade, foreignKey.DeleteBehavior, "Deleting a track shape must remove its points by the foreign key cascade!");
        }
    }

    #endregion // Methods
}