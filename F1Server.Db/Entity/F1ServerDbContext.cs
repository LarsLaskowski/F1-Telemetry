using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

using F1Server.Core.Exceptions;
using F1Server.Core.Interfaces;
using F1Server.Data;
using F1Server.Db.Data;
using F1Server.Db.Entity.Seed;
using F1Server.Db.Entity.Tables;
using F1Server.Db.Enumerations;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using MySqlConnector;

using Npgsql;

[assembly: InternalsVisibleToAttribute("F1Server.Tests")]

namespace F1Server.Db.Entity;

/// <summary>
/// Accessing the database
/// </summary>
public sealed class F1ServerDbContext : DbContext
{
    #region Constants

    /// <summary>
    /// Default host name used when no database host is configured
    /// </summary>
    private const string Localhost = "localhost";

    /// <summary>
    /// Message of the exception thrown when the MariaDB / MySQL server version cannot be read
    /// </summary>
    private const string MariaDbVersionUnreadable = "The MariaDB / MySQL server version could not be read";

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Single stateless command interceptor instance shared by all context instances
    /// </summary>
    private static readonly CommandInterceptor _commandInterceptor = new();

    /// <summary>
    /// Indicates whether the database configuration has already been logged (0 = not yet, 1 = logged)
    /// </summary>
    private static int _configurationLogged;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="F1ServerDbContext"/> class
    /// </summary>
    public F1ServerDbContext()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="F1ServerDbContext"/> class from pre-built options.
    /// This constructor is used by the context pool behind <see cref="RepositoryFactory"/>
    /// </summary>
    /// <param name="options">Pre-built context options</param>
    public F1ServerDbContext(DbContextOptions<F1ServerDbContext> options)
        : base(options)
    {
        var applicationData = ResolveApplicationData(RepositoryFactory.ServiceProvider);

        AppMetrics = applicationData?.AppMetrics;
        Logger = applicationData?.Logger;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Version information from used database server
    /// </summary>
    public static string? DbServerVersion { get; private set; }

    /// <summary>
    /// Used sql server type
    /// </summary>
    public static SqlServerType DbServerType { get; private set; }

    /// <summary>
    /// Connection string
    /// </summary>
    public static string ConnectionString { get; private set; } = string.Empty;

    /// <summary>
    /// Access to application metrics for tracking performance and errors
    /// </summary>
    public IAppMetrics? AppMetrics { get; }

    /// <summary>
    /// Gets the logger instance used for logging messages and events
    /// </summary>
    public ILogger? Logger { get; }

    /// <summary>
    /// Last error
    /// </summary>
    public string? LastError
    {
        get;
        set
        {
            field = value;

            if (string.IsNullOrWhiteSpace(value) == false)
            {
                AppMetrics?.DbErrorCount.Add(1);
            }
        }
    }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Builds the context options shared by all pooled context instances. The database configuration
    /// is read from the environment variables once and reused for every pooled context
    /// </summary>
    /// <param name="serviceProvider">Service provider used to resolve logging and metrics; may be null</param>
    /// <returns>Configured context options</returns>
    internal static DbContextOptions<F1ServerDbContext> BuildOptions(IServiceProvider? serviceProvider)
    {
        var applicationData = ResolveApplicationData(serviceProvider);
        var optionsBuilder = new DbContextOptionsBuilder<F1ServerDbContext>();

        ConfigureOptions(optionsBuilder, applicationData?.Logger, applicationData?.AppMetrics);

        return optionsBuilder.Options;
    }

    /// <summary>
    /// Splits a configured server address into host and port. An IPv6 literal is recognized unbracketed
    /// (<c>::1</c>, without a port) and in brackets (<c>[::1]</c> or <c>[::1]:port</c>); any other value
    /// is split at its first colon
    /// </summary>
    /// <param name="server">Configured server address, optionally with a port as <c>host:port</c></param>
    /// <param name="defaultPort">Port used when the address carries none, a non-numeric one or one outside 1 to 65535</param>
    /// <returns>The host and the port</returns>
    internal static (string Host, uint Port) SplitServerAddress(string server, uint defaultPort)
    {
        if (string.IsNullOrWhiteSpace(server))
        {
            return (Localhost, defaultPort);
        }

        if (TrySplitBracketedAddress(server, out var bracketedHost, out var bracketedPortText))
        {
            return (bracketedHost, ParsePort(bracketedPortText, defaultPort));
        }

        if (IsIpv6Literal(server))
        {
            return (server, defaultPort);
        }

        var separatorIndex = server.IndexOf(':');

        if (separatorIndex < 0)
        {
            return (server, defaultPort);
        }

        var host = separatorIndex == 0 ? Localhost : server[..separatorIndex];

        return (host, ParsePort(server[(separatorIndex + 1)..], defaultPort));
    }

    #endregion // Static methods

    #region Private methods

    /// <summary>
    /// Determines whether a text is an IPv6 literal that is safe to hand to a database provider: the text is read
    /// as an IPv6 address and consists only of letters, digits, <c>:</c>, <c>.</c>, <c>%</c>, <c>-</c> and <c>_</c>
    /// </summary>
    /// <param name="text">Text to check</param>
    /// <returns>True if the text is an IPv6 literal, otherwise false</returns>
    private static bool IsIpv6Literal(string text)
    {
        if (IPAddress.TryParse(text, out var address) == false
            || address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        return text.All(character => char.IsAsciiLetterOrDigit(character) || character is ':' or '.' or '%' or '-' or '_');
    }

    /// <summary>
    /// Splits a bracketed IPv6 address of the form <c>[literal]</c> or <c>[literal]:port</c>
    /// </summary>
    /// <param name="server">Configured server address</param>
    /// <param name="host">The IPv6 literal without brackets, empty when the method returns false</param>
    /// <param name="portText">The text after the closing bracket and the colon, empty when there is none</param>
    /// <returns>True if the address has the bracketed form with an IPv6 literal, otherwise false</returns>
    private static bool TrySplitBracketedAddress(string server, out string host, out string portText)
    {
        host = string.Empty;
        portText = string.Empty;

        if (server.StartsWith('[') == false)
        {
            return false;
        }

        var closingIndex = server.IndexOf(']');

        if (closingIndex < 0)
        {
            return false;
        }

        var literal = server[1..closingIndex];
        var rest = server[(closingIndex + 1)..];

        if (IsIpv6Literal(literal) == false || (rest.Length > 0 && rest[0] != ':'))
        {
            return false;
        }

        host = literal;
        portText = rest.Length > 0 ? rest[1..] : string.Empty;

        return true;
    }

    /// <summary>
    /// Reads a port text
    /// </summary>
    /// <param name="portText">Text of the port</param>
    /// <param name="defaultPort">Port returned when the text is no number or the number is outside 1 to 65535</param>
    /// <returns>The port</returns>
    private static uint ParsePort(string portText, uint defaultPort)
    {
        if (uint.TryParse(portText, out var port) && port is >= 1 and <= 65535)
        {
            return port;
        }

        return defaultPort;
    }

    /// <summary>
    /// Determines in a thread-safe way whether the database configuration should be logged.
    /// Returns true only for the first call within the process lifetime
    /// </summary>
    /// <returns>True if the configuration has not been logged yet, otherwise false</returns>
    private static bool ShouldLogConfiguration()
    {
        return Interlocked.CompareExchange(ref _configurationLogged, 1, 0) == 0;
    }

    /// <summary>
    /// Resolves the shared application data from the given service provider
    /// </summary>
    /// <param name="serviceProvider">Service provider; may be null</param>
    /// <returns>Application data or null if it cannot be resolved</returns>
    private static F1ServerApplicationData? ResolveApplicationData(IServiceProvider? serviceProvider)
    {
        try
        {
            return serviceProvider?.GetRequiredService<F1ServerApplicationData>();
        }
        catch (Exception ex)
        {
            // No logger is available yet at this point, so report the failure on the console instead;
            // the context then keeps running, but without logging/metrics
            Console.Error.WriteLine($"Failed to resolve {nameof(F1ServerApplicationData)}, continuing without logging/metrics: {ex.Message}");

            return null;
        }
    }

    /// <summary>
    /// Detects the configured database server type and configures the matching provider options
    /// </summary>
    /// <param name="optionsBuilder">Options builder</param>
    /// <param name="logger">Logger used for configuration messages</param>
    /// <param name="appMetrics">Application metrics used for error counting</param>
    /// <exception cref="NotSupportedException">Thrown when the detected server type is not supported</exception>
    private static void ConfigureOptions(DbContextOptionsBuilder optionsBuilder, ILogger? logger, IAppMetrics? appMetrics)
    {
        DbServerType = DetectServerType();

        if (DbServerType != SqlServerType.Unknown)
        {
            var database = Environment.GetEnvironmentVariable("F1SERVER_DB_NAME");
            var server = Environment.GetEnvironmentVariable("F1SERVER_DB_HOST");
            var userId = Environment.GetEnvironmentVariable("F1SERVER_DB_USER");
            var passwd = Environment.GetEnvironmentVariable("F1SERVER_DB_PASSWORD");

            if (string.IsNullOrWhiteSpace(userId))
            {
                userId = "f1telemetry";
            }

            if (string.IsNullOrWhiteSpace(database))
            {
                database = "f1telemetry";
            }

            var dbConfigOptions = new DatabaseConfigurationData
                                  {
                                      OptionsBuilder = optionsBuilder,
                                      Database = database,
                                      Server = server ?? Localhost,
                                      User = userId,
                                      Password = passwd ?? string.Empty,
                                      Logger = logger,
                                      AppMetrics = appMetrics
                                  };

            if (DbServerType == SqlServerType.MariaDb)
            {
                ConfigureMariaDb(dbConfigOptions);
            }
            else if (DbServerType == SqlServerType.MsSqlServer)
            {
                var trustServerCertificate = Environment.GetEnvironmentVariable("F1SERVER_DB_MSSQL_TRUST_SERVER_CERTIFICATE");

                dbConfigOptions.TrustServerCertificate = bool.TryParse(trustServerCertificate, out var parsedTrustServerCertificate) == false || parsedTrustServerCertificate;

                ConfigureMicrosoftSql(dbConfigOptions);
            }
            else if (DbServerType == SqlServerType.PostgreSql)
            {
                ConfigurePostgreSql(dbConfigOptions);
            }
            else if (DbServerType == SqlServerType.InMemory)
            {
                ConfigureInMemory(dbConfigOptions);
            }
            else
            {
                logger?.UnsupportedDatabaseServerType(DbServerType);

                throw new NotSupportedException($"The {DbServerType} is not supported!");
            }
        }

        var traceDbCommands = Environment.GetEnvironmentVariable("F1SERVER_TRACE_DB_COMMANDS");

        if (bool.TryParse(traceDbCommands, out var isTraceDbCommandsEnabled) && isTraceDbCommandsEnabled)
        {
            optionsBuilder.AddInterceptors(_commandInterceptor);
        }
    }

    /// <summary>
    /// Detect sql server type mode
    /// </summary>
    /// <returns>Detected sql server type</returns>
    /// <exception cref="DbException">Unknown mode</exception>
    private static SqlServerType DetectServerType()
    {
        var serverType = Environment.GetEnvironmentVariable("F1SERVER_DATABASE_TYPE");

        // Not set? Set default to MariaDb
        if (string.IsNullOrWhiteSpace(serverType))
        {
            serverType = "1";
        }

        return serverType switch
               {
                   "1" => SqlServerType.MariaDb,
                   "2" => SqlServerType.MsSqlServer,
                   "3" => SqlServerType.PostgreSql,
                   "99" => SqlServerType.InMemory,
                   _ => throw new DbException($"Unknown sql server type or not specified - detected value: {serverType}"),
               };
    }

    /// <summary>
    /// Configure MariaDB connection
    /// </summary>
    /// <param name="databaseConfiguration">Database configuration data</param>
    private static void ConfigureMariaDb(DatabaseConfigurationData databaseConfiguration)
    {
        var (serverName, serverPort) = SplitServerAddress(databaseConfiguration.Server, 3306);

        ServerVersion? dbServerVersion = null;

        if (databaseConfiguration.Logger is not null && ShouldLogConfiguration())
        {
            databaseConfiguration.Logger.ConfiguringMariaDb(serverName, databaseConfiguration.Database, databaseConfiguration.User);
        }

        var connectionStringBuilder = new MySqlConnectionStringBuilder
                                      {
                                          ApplicationName = "F1Server",
                                          Database = databaseConfiguration.Database,
                                          Port = serverPort,
                                          Server = serverName,
                                          UserID = databaseConfiguration.User,
                                          Password = databaseConfiguration.Password,
                                          UseCompression = true
                                      };

        ConnectionString = connectionStringBuilder.ConnectionString;

        if (string.IsNullOrEmpty(DbServerVersion))
        {
            using (var connection = new MySqlConnection(ConnectionString))
            {
                try
                {
                    connection.Open();

                    DbServerVersion = connection.ServerVersion;

                    dbServerVersion = ServerVersion.Parse(connection.ServerVersion);
                }
                catch (Exception ex)
                {
                    RecordConfigurationError(databaseConfiguration.AppMetrics, ex);

                    databaseConfiguration.Logger?.ErrorConnectingMariaDb(ex);

                    throw new DbException(MariaDbVersionUnreadable, ex);
                }
            }
        }
        else
        {
            if (ServerVersion.TryParse(DbServerVersion, out dbServerVersion) == false)
            {
                databaseConfiguration.Logger?.ErrorParsingServerVersion(DbServerVersion);

                throw new DbException(MariaDbVersionUnreadable);
            }
        }

        databaseConfiguration.OptionsBuilder.UseMySql(ConnectionString,
                                                      dbServerVersion,
                                                      contextOptions =>
                                                      {
                                                          contextOptions.MigrationsAssembly("F1Server.Db.MySqlMigrations");
                                                          contextOptions.EnableRetryOnFailure();
                                                      });
    }

    /// <summary>
    /// Configure Microsoft SQL Server connection
    /// </summary>
    /// <param name="databaseConfiguration">Database configuration data</param>
    private static void ConfigureMicrosoftSql(DatabaseConfigurationData databaseConfiguration)
    {
        if (databaseConfiguration.Logger is not null && ShouldLogConfiguration())
        {
            databaseConfiguration.Logger.ConfiguringMicrosoftSql(databaseConfiguration.Server, databaseConfiguration.Database, databaseConfiguration.User);
        }

        var connectionStringBuilder = new SqlConnectionStringBuilder
                                      {
                                          ApplicationName = "F1Server",
                                          DataSource = databaseConfiguration.Server,
                                          InitialCatalog = databaseConfiguration.Database,
                                          UserID = databaseConfiguration.User,
                                          Password = databaseConfiguration.Password,
                                          MultipleActiveResultSets = false,
                                          IntegratedSecurity = false,
                                          TrustServerCertificate = databaseConfiguration.TrustServerCertificate
                                      };

        ConnectionString = connectionStringBuilder.ConnectionString;

        // Gets the server version only if not set
        if (string.IsNullOrEmpty(DbServerVersion))
        {
            using (var connection = new SqlConnection(ConnectionString))
            {
                try
                {
                    connection.Open();

                    DbServerVersion = connection.ServerVersion;
                }
                catch (Exception ex)
                {
                    databaseConfiguration.Logger?.ErrorConnectingMicrosoftSql(ex);

                    RecordConfigurationError(databaseConfiguration.AppMetrics, ex);
                }
            }
        }

        databaseConfiguration.OptionsBuilder.UseSqlServer(ConnectionString,
                                                          contextOptions =>
                                                          {
                                                              contextOptions.MigrationsAssembly("F1Server.Db.MsSqlMigrations");
                                                              contextOptions.EnableRetryOnFailure();
                                                          });
    }

    /// <summary>
    /// Configure PostgreSQL connection
    /// </summary>
    /// <param name="databaseConfiguration">Database configuration data</param>
    private static void ConfigurePostgreSql(DatabaseConfigurationData databaseConfiguration)
    {
        var (serverName, serverPort) = SplitServerAddress(databaseConfiguration.Server, 5432);

        if (databaseConfiguration.Logger is not null && ShouldLogConfiguration())
        {
            databaseConfiguration.Logger.ConfiguringPostgreSql(serverName, databaseConfiguration.Database, databaseConfiguration.User);
        }

        var connectionStringBuilder = new NpgsqlConnectionStringBuilder
                                      {
                                          ApplicationName = "F1Server",
                                          Database = databaseConfiguration.Database,
                                          Host = serverName,
                                          Port = (int)serverPort,
                                          Username = databaseConfiguration.User,
                                          Password = databaseConfiguration.Password,
                                      };

        ConnectionString = connectionStringBuilder.ConnectionString;

        // Gets the server version only if not set
        if (string.IsNullOrEmpty(DbServerVersion))
        {
            using (var connection = new NpgsqlConnection(ConnectionString))
            {
                try
                {
                    connection.Open();

                    var sql = "SELECT version()";

                    using var cmd = new NpgsqlCommand(sql, connection);

                    DbServerVersion = cmd.ExecuteScalar()?.ToString();
                }
                catch (Exception ex)
                {
                    RecordConfigurationError(databaseConfiguration.AppMetrics, ex);

                    databaseConfiguration.Logger?.ErrorConnectingPostgreSql(ex);
                }
            }
        }

        databaseConfiguration.OptionsBuilder.UseNpgsql(ConnectionString,
                                                       contextOptions =>
                                                       {
                                                           contextOptions.MigrationsAssembly("F1Server.Db.PostgreSqlMigrations");
                                                           contextOptions.EnableRetryOnFailure();
                                                       });
    }

    /// <summary>
    /// Configure InMemory connection for testing only
    /// </summary>
    /// <param name="databaseConfiguration">Database configuration data</param>
    private static void ConfigureInMemory(DatabaseConfigurationData databaseConfiguration)
    {
        var testAssembly = "F1Server.Tests, ";

        if (Array.Exists(AppDomain.CurrentDomain.GetAssemblies(), a => a.FullName?.StartsWith(testAssembly, StringComparison.OrdinalIgnoreCase) == true))
        {
            databaseConfiguration.OptionsBuilder.UseInMemoryDatabase("F1TelemetryTest")
                                                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning));
        }
        else
        {
            throw new InvalidOperationException("InMemory database can only used in unit tests!");
        }
    }

    /// <summary>
    /// Records a failed connection attempt during configuration in the application metrics
    /// </summary>
    /// <param name="appMetrics">Application metrics; may be null</param>
    /// <param name="exception">Exception that occurred</param>
    private static void RecordConfigurationError(IAppMetrics? appMetrics, Exception exception)
    {
        appMetrics?.DbErrorCount.Add(1, new KeyValuePair<string, object?>("ExceptionType", exception.GetType().Name));
    }

    /// <summary>
    /// Configures the one-to-many relationships between the entities and their delete behavior
    /// </summary>
    /// <param name="modelBuilder">Model builder of the context</param>
    private static void ConfigureRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SessionEntity>()
                    .HasMany(obj => obj.Participants)
                    .WithOne(obj => obj.Session)
                    .HasForeignKey(obj => obj.SessionId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<SessionEntity>()
                    .HasMany(obj => obj.FinalClassifications)
                    .WithOne(obj => obj.Session)
                    .HasForeignKey(obj => obj.SessionId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ParticipantEntity>()
                    .HasMany(obj => obj.Laps)
                    .WithOne(obj => obj.Participant)
                    .HasForeignKey(obj => obj.ParticipantId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<LapEntity>()
                    .HasMany(obj => obj.Telemetries)
                    .WithOne(obj => obj.Lap)
                    .HasForeignKey(obj => obj.LapNumberId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ChampionshipEntity>()
                    .HasMany(obj => obj.Tracks)
                    .WithOne(obj => obj.Championship)
                    .HasForeignKey(obj => obj.ChampionshipId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ChampionshipEntity>()
                    .HasMany(obj => obj.Points)
                    .WithOne(obj => obj.Championship)
                    .HasForeignKey(obj => obj.ChampionshipId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TrackShapeEntity>()
                    .HasMany(obj => obj.Points)
                    .WithOne(obj => obj.TrackShape)
                    .HasForeignKey(obj => obj.TrackShapeId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Cascade);
    }

    #endregion // Private methods

    #region DbContext

    /// <inheritdoc />
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (optionsBuilder.IsConfigured == false)
        {
            ConfigureOptions(optionsBuilder, Logger, AppMetrics);
        }

        base.OnConfiguring(optionsBuilder);
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GameVersionEntity>();
        modelBuilder.Entity<TrackEntity>();
        modelBuilder.Entity<SessionEntity>();
        modelBuilder.Entity<ParticipantEntity>();
        modelBuilder.Entity<TeamEntity>();
        modelBuilder.Entity<LapEntity>();
        modelBuilder.Entity<DriverEntity>();
        modelBuilder.Entity<TeamEntity>();
        modelBuilder.Entity<FinalClassificationEntity>();
        modelBuilder.Entity<CarTelemetryEntity>();
        modelBuilder.Entity<SessionAttributesEntity>();
        modelBuilder.Entity<ChampionshipEntity>();
        modelBuilder.Entity<ChampionshipTrackEntity>();
        modelBuilder.Entity<ChampionshipPointsEntity>();
        modelBuilder.Entity<TrackShapeEntity>();
        modelBuilder.Entity<TrackShapePointEntity>();

        modelBuilder.Entity<ParticipantEntity>().Navigation(p => p.Nationality).AutoInclude();
        modelBuilder.Entity<ParticipantEntity>().Navigation(p => p.Team).AutoInclude();
        modelBuilder.Entity<ParticipantEntity>().Navigation(p => p.Driver).AutoInclude();
        modelBuilder.Entity<ChampionshipEntity>().Navigation(t => t.GameVersion).AutoInclude();
        modelBuilder.Entity<ChampionshipEntity>().Navigation(t => t.Tracks).AutoInclude();
        modelBuilder.Entity<ChampionshipEntity>().Navigation(t => t.Points).AutoInclude();
        modelBuilder.Entity<ChampionshipTrackEntity>().Navigation(t => t.QualifyingSession).AutoInclude();
        modelBuilder.Entity<ChampionshipTrackEntity>().Navigation(t => t.SprintQualifyingSession).AutoInclude();
        modelBuilder.Entity<ChampionshipTrackEntity>().Navigation(t => t.SprintSession).AutoInclude();
        modelBuilder.Entity<ChampionshipTrackEntity>().Navigation(t => t.RaceSession).AutoInclude();

        ConfigureRelationships(modelBuilder);

        modelBuilder.ApplyConfiguration(new TrackSeedConfiguration());
        modelBuilder.ApplyConfiguration(new DriverSeedConfiguration());
        modelBuilder.ApplyConfiguration(new NationalitySeedConfiguration());
        modelBuilder.ApplyConfiguration(new TeamSeedConfiguration());

        base.OnModelCreating(modelBuilder);
    }

    #endregion // DbContext
}