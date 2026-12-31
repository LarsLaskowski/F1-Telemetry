using System.Runtime.CompilerServices;

using F1Server.Core;
using F1Server.Core.EventArgs;
using F1Server.Core.Interfaces;
using F1Server.Data;
using F1Server.Observability;
using F1Server.Service;
using F1Server.Telemetry;
using F1Server.WebApi;
using F1Server.WebApi.Core;

using Microsoft.Extensions.DependencyInjection;

[assembly: InternalsVisibleToAttribute("F1Server.Tests")]

namespace F1Server;

/// <summary>
/// Class for starting the project. Uses <see cref="Console"/> output instead of <see cref="Microsoft.Extensions.Logging.ILogger"/>
/// throughout, since most of the startup flow runs before or independently of the DI-configured, opt-in
/// OpenTelemetry logging pipeline, which is only wired up when OTLP logging environment variables are present
/// </summary>
public static class Program
{
    #region Constants

    /// <summary>
    /// Result text of a successful configuration step
    /// </summary>
    private const string SuccessMessage = "successfully!";

    /// <summary>
    /// Result text of a failed configuration step
    /// </summary>
    private const string FailureMessage = "failed!";

    /// <summary>
    /// Root directory of the raw packet logs in the container
    /// </summary>
    private const string PacketLoggingRoot = "/var/f1-telemetry";

    /// <summary>
    /// Text printed instead of an OTLP endpoint or telemetry host that cannot be told apart from a possible credential
    /// </summary>
    private const string UnreadableHost = "(not a valid URL)";

    #endregion // Constants

    #region Fields

    private static int _currentGameVersion;
    private static ulong _currentSessionId;
    private static bool _useLogging;

    #endregion // Fields

    #region Methods

    /// <summary>
    /// Main entry point
    /// </summary>
    /// <param name="args">Command line arguments</param>
    /// <returns>The process exit code</returns>
    public static int Main(string[] args)
    {
        var runInDocker = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";

        Console.WriteLine($"F1 telemetry service starting (version: {ServiceInformation.ServiceVersion})...");
        Console.WriteLine($"System has {Environment.ProcessorCount} processors/cores");

        var databaseState = CheckDatabaseConfiguration();

        if (databaseState == DatabaseConfigurationState.Incomplete)
        {
            return 1;
        }

        var hasDatabase = databaseState == DatabaseConfigurationState.Configured;
        var activateWeb = CheckWebConfiguration(hasDatabase);

        var serviceProvider = StartupServiceProvider();

        CheckObservability(serviceProvider);
        CheckTelemetry(serviceProvider);

        var telemetryClient = new TelemetryClient(serviceProvider, hasDatabase, activateWeb);

        telemetryClient.PacketReceived += OnPacketReceived;
        telemetryClient.ConnectionStatusChanged += OnConnectionStatusChanged;
        telemetryClient.ProcessingError += OnProcessingError;
        telemetryClient.StatisticsOutput += OnStatisticsOutput;

        if (telemetryClient.Startup() == false)
        {
            WriteDatabaseStartupFailure(telemetryClient.LastError);

            ShutdownObservability(serviceProvider);

            return 1;
        }

        var hasError = StartProgram(args, runInDocker, telemetryClient);

        telemetryClient.PacketReceived -= OnPacketReceived;
        telemetryClient.StatisticsOutput -= OnStatisticsOutput;

        Console.WriteLine("Exit!");

        if (hasError)
        {
            ShutdownObservability(serviceProvider);

            return 1;
        }

        return 0;
    }

    /// <summary>
    /// Writes the telemetry statistics to the console
    /// </summary>
    /// <param name="statistics">Statistic data</param>
    /// <param name="useLogging">Whether the packet logging statistics have to be written</param>
    internal static void WriteStatistics(TelemetryStatistics statistics, bool useLogging)
    {
        Console.WriteLine("-------------------------- Statistics --------------------------");
        Console.WriteLine($"Total packets                      : {statistics.PacketsReceivedTotal}");
        Console.WriteLine($"Packets received in current session: {statistics.PacketsReceivedCurrentSession}");
        Console.WriteLine($"Packets received in last session   : {statistics.PacketsReceivedLastSession}");
        Console.WriteLine($"Average packet processing time     : {statistics.AveragePacketProcessingTime:F2} ms");
        Console.WriteLine($"Packages queued for processing     : {statistics.PacketsInQueue}");
        Console.WriteLine($"Packages queued in packet processor: {statistics.PacketsInProcessorQueue}");

        if (useLogging)
        {
            Console.WriteLine($"Average packet log time            : {statistics.AveragePacketLogTime:F2} ms");
        }
    }

    /// <summary>
    /// Decides whether the raw packet logging is switched on and configures the telemetry client accordingly
    /// </summary>
    /// <param name="telemetryClient">Telemetry client to configure</param>
    /// <param name="runInDocker">Whether the application runs in the container</param>
    /// <param name="loggingSetting">Value of the packet logging setting</param>
    /// <param name="loggingRoot">Root directory of the packet logs</param>
    /// <returns>Whether the packet logging is switched on</returns>
    internal static bool ConfigurePacketLogging(TelemetryClient telemetryClient, bool runInDocker, string? loggingSetting, string loggingRoot)
    {
        if (runInDocker == false)
        {
            if (loggingSetting == "true")
            {
                Console.WriteLine("Telemetry logging is only available in the container!");
            }

            return false;
        }

        if (loggingSetting != "true")
        {
            Console.WriteLine("Logging is not enabled!");

            return false;
        }

        if (Directory.Exists(loggingRoot) == false)
        {
            Console.WriteLine($"Telemetry logging not activated: {loggingRoot} does not exist!");

            return false;
        }

        telemetryClient.UsePacketLogging = true;
        telemetryClient.PacketLoggingPath = $"{loggingRoot}/#Version/#Session/#PacketType";
        telemetryClient.PacketLoggingProtocolName = $"{loggingRoot}/#Version/#Session/received-packets.log";

        Console.WriteLine("Activating telemetry logging");
        Console.WriteLine($"Set logging path to {telemetryClient.PacketLoggingPath}");

        return true;
    }

    /// <summary>
    /// Reads and outputs the database configuration from the environment variables
    /// </summary>
    /// <returns>The state of the database configuration</returns>
    internal static DatabaseConfigurationState CheckDatabaseConfiguration()
    {
        var host = Environment.GetEnvironmentVariable("F1SERVER_DB_HOST");
        var name = Environment.GetEnvironmentVariable("F1SERVER_DB_NAME");
        var hasHost = string.IsNullOrWhiteSpace(host) == false;
        var hasName = string.IsNullOrWhiteSpace(name) == false;

        if (hasHost && hasName)
        {
            Console.WriteLine("Database information found:");
            Console.WriteLine($"   Database host: {host}");
            Console.WriteLine($"   Database name: {name}");

            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("F1SERVER_DB_USER")) == false)
            {
                Console.WriteLine($"   Database user: {Environment.GetEnvironmentVariable("F1SERVER_DB_USER")}");
            }
            else
            {
                Console.WriteLine("   Database user not exists!");
            }

            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("F1SERVER_DB_PASSWORD")) == false)
            {
                Console.WriteLine("   Database user password is existing");
            }
            else
            {
                Console.WriteLine("   Database user password not exists!");
            }

            return DatabaseConfigurationState.Configured;
        }

        if (hasHost || hasName)
        {
            Console.Error.WriteLine($"Database configuration incomplete, the service stops: {(hasHost ? "F1SERVER_DB_NAME" : "F1SERVER_DB_HOST")} is not set");

            return DatabaseConfigurationState.Incomplete;
        }

        Console.WriteLine("   Database information not exists!");

        return DatabaseConfigurationState.NotConfigured;
    }

    /// <summary>
    /// Reads and outputs the web interface configuration from the environment variables
    /// </summary>
    /// <param name="hasDatabase">Whether a usable database configuration exists</param>
    /// <returns>Whether the web interface should be activated</returns>
    internal static bool CheckWebConfiguration(bool hasDatabase)
    {
        var webEnabled = Environment.GetEnvironmentVariable("F1SERVER_WEB")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true;

        if (webEnabled && hasDatabase)
        {
            Console.WriteLine("   Activating web interface");

            return true;
        }

        if (webEnabled)
        {
            Console.WriteLine("   No web interface: F1SERVER_WEB needs F1SERVER_DB_HOST and F1SERVER_DB_NAME");
        }
        else
        {
            Console.WriteLine("   No web interface");
        }

        return false;
    }

    /// <summary>
    /// Writes the database start-up failure to the standard error output
    /// </summary>
    /// <param name="lastError">Error text of the failed start-up</param>
    internal static void WriteDatabaseStartupFailure(string? lastError)
    {
        Console.Error.WriteLine("Database start-up failed, the service stops:");
        Console.Error.WriteLine(lastError);
    }

    /// <summary>
    /// Flushes and shuts down the observability providers
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    internal static void ShutdownObservability(IServiceProvider serviceProvider)
    {
        serviceProvider.GetRequiredService<ObservabilityConfiguration>().Dispose();
        serviceProvider.GetRequiredService<F1ServerApplicationData>().LoggerFactory?.Dispose();
    }

    /// <summary>
    /// Writes the start-up lines of the enabled observability configuration; the endpoints are written without user
    /// info, query and fragment, and as <see cref="UnreadableHost"/> when an unescaped at sign follows the authority
    /// </summary>
    /// <param name="settings">The <see cref="ObservabilitySettings"/> to describe</param>
    /// <param name="output">The <see cref="TextWriter"/> the lines are written to</param>
    internal static void WriteObservabilitySettings(ObservabilitySettings settings, TextWriter output)
    {
        output.WriteLine("Observability enabled:");
        output.WriteLine("   Target          : " + settings.Target);
        output.WriteLine("   Traces endpoint : " + FormatEndpoint(settings.TracesEndpoint));
        output.WriteLine("   Metrics endpoint: " + FormatEndpoint(settings.MetricsEndpoint));
        output.WriteLine("   Logging endpoint: " + FormatEndpoint(settings.LoggingEndpoint));
    }

    /// <summary>
    /// Configures telemetry settings for the application based on environment variables
    /// </summary>
    /// <param name="serviceProvider">The <see cref="IServiceProvider"/> instance used to resolve the <see cref="TelemetryConfiguration"/> service</param>
    internal static void CheckTelemetry(IServiceProvider serviceProvider)
    {
        var telemetryConfig = serviceProvider.GetRequiredService<TelemetryConfiguration>();

        var telemetryHost = Environment.GetEnvironmentVariable("F1SERVER_TELEMETRY_HOST");
        var telemetryBucket = Environment.GetEnvironmentVariable("F1SERVER_TELEMETRY_BUCKET");
        var telemetryOrg = Environment.GetEnvironmentVariable("F1SERVER_TELEMETRY_ORGANIZATION");
        var telemetryToken = Environment.GetEnvironmentVariable("F1SERVER_TELEMETRY_TOKEN");

        if (string.IsNullOrEmpty(telemetryHost) == false
            && string.IsNullOrEmpty(telemetryBucket) == false
            && string.IsNullOrEmpty(telemetryOrg) == false
            && string.IsNullOrEmpty(telemetryToken) == false)
        {
            Console.Write("Configuring live telemetry...");

            Console.WriteLine(telemetryConfig.SetConfigurationData(telemetryHost, telemetryBucket, telemetryOrg, telemetryToken) ? SuccessMessage : FailureMessage);

            WriteTelemetrySettings(telemetryConfig, Console.Out);
        }
        else
        {
            Console.WriteLine("Live telemetry not available!");
        }
    }

    /// <summary>
    /// Writes the start-up lines of the live telemetry configuration; the host is written without user info, query and
    /// fragment, and the token only as available
    /// </summary>
    /// <param name="configuration">The <see cref="TelemetryConfiguration"/> to describe</param>
    /// <param name="output">The <see cref="TextWriter"/> the lines are written to</param>
    internal static void WriteTelemetrySettings(TelemetryConfiguration configuration, TextWriter output)
    {
        output.WriteLine("   Host        : " + FormatTelemetryHost(configuration.InfluxDbHost));
        output.WriteLine("   Bucket      : " + configuration.Bucket);
        output.WriteLine("   Organization: " + configuration.Organization);
        output.WriteLine("   Token:      : available");
    }

    /// <summary>
    /// Formats an endpoint for output as scheme, host, non-default port and path, without user info, query and fragment
    /// </summary>
    /// <param name="endpoint">The endpoint to format, or <c>null</c> when it is not set</param>
    /// <returns>
    /// The formatted endpoint, an empty string when it is not set, or <see cref="UnreadableHost"/> when an unescaped at
    /// sign follows the authority
    /// </returns>
    private static string FormatEndpoint(Uri? endpoint)
    {
        if (endpoint is null)
        {
            return string.Empty;
        }

        if (HasAtSignAfterAuthority(endpoint))
        {
            return UnreadableHost;
        }

        return endpoint.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
    }

    /// <summary>
    /// Formats the configured telemetry host for output without any credential: a URL as <see cref="FormatEndpoint"/>
    /// does, any other value as its host only
    /// </summary>
    /// <param name="host">The configured host</param>
    /// <returns>The printable host, or <see cref="UnreadableHost"/> when none can be told apart from a credential</returns>
    private static string FormatTelemetryHost(string host)
    {
        // "name:port" and "user:password@name" parse as absolute URIs too, with the first part as scheme and no host
        if (Uri.TryCreate(host, UriKind.Absolute, out var uri)
            && string.IsNullOrEmpty(uri.Host) == false)
        {
            var url = FormatEndpoint(uri);

            // For schemes such as ftp .NET knows no query and escapes the ? into the path, so the text is cut there
            var queryStart = url.IndexOf("%3F", StringComparison.OrdinalIgnoreCase);

            return queryStart < 0 ? url : url[..queryStart];
        }

        if (host.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal) == false
            && Uri.TryCreate($"{Uri.UriSchemeHttp}{Uri.SchemeDelimiter}{host}", UriKind.Absolute, out var prefixedUri)
            && HasAtSignAfterAuthority(prefixedUri) == false)
        {
            return prefixedUri.Host;
        }

        return UnreadableHost;
    }

    /// <summary>
    /// Checks for an at sign behind the authority; an unescaped slash, question mark or number sign in a password ends
    /// the authority early and moves the rest of the password there
    /// </summary>
    /// <param name="uri">The parsed URI</param>
    /// <returns>Whether an unescaped at sign follows the authority</returns>
    private static bool HasAtSignAfterAuthority(Uri uri)
    {
        // The original text is read, because .NET removes dot segments, and an at sign with them, from the parsed path
        var text = uri.OriginalString.AsSpan().TrimStart();

        // Only the scheme itself is removed: in a value without a scheme the first colon can stand in the password
        if (text.StartsWith(uri.Scheme, StringComparison.OrdinalIgnoreCase)
            && text[uri.Scheme.Length..].StartsWith(':'))
        {
            text = text[(uri.Scheme.Length + 1)..];
        }

        text = text.TrimStart(@"/\");

        var authorityEnd = text.IndexOfAny(@"/\?#");

        return authorityEnd >= 0 && text[authorityEnd..].Contains('@');
    }

    /// <summary>
    /// Initializes and configures a new <see cref="ServiceProvider"/> instance with the required services
    /// </summary>
    /// <returns>A <see cref="ServiceProvider"/> containing the configured services</returns>
    private static ServiceProvider StartupServiceProvider()
    {
        var services = new ServiceCollection();

        services.AddSingleton(new F1ServerApplicationData());
        services.AddSingleton(new ObservabilityConfiguration());
        services.AddSingleton(new TelemetryConfiguration());
        services.AddSingleton(CrossOriginSettings.Read(Environment.GetEnvironmentVariable, Console.Error));
        services.AddSingleton(AllowedHostSettings.Read(Environment.GetEnvironmentVariable, Console.Error));

        // A packet analyzer reuses its transformations and is therefore stateful, every consumer gets its own instance
        services.AddTransient<PacketAnalyzer>();

        // The startup project wires the transport layer, so the service layer only depends on the abstraction
        services.AddSingleton<IWebHosting, WebHosting>();

        services.AddOpenTelemetry();

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Check whether telemetry is enabled
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    private static void CheckObservability(IServiceProvider serviceProvider)
    {
        var settings = ObservabilitySettings.Read(Environment.GetEnvironmentVariable, Console.Error);

        var observabilityConfig = serviceProvider.GetRequiredService<Observability.ObservabilityConfiguration>();
        var applicationData = serviceProvider.GetRequiredService<F1ServerApplicationData>();

        if (settings.IsEnabled
            && applicationData != null)
        {
            WriteObservabilitySettings(settings, Console.Out);

            observabilityConfig.ConfigureObservability(settings);

            Console.Write("Configuring tracing...");

            applicationData.IsTracingConfigured = observabilityConfig.ConfigureTracing();

            Console.WriteLine(applicationData.IsTracingConfigured ? SuccessMessage : FailureMessage);

            Console.Write("Configuring metrics...");

            applicationData.IsMetricsConfigured = observabilityConfig.ConfigureMetrics(serviceProvider);

            Console.WriteLine(applicationData.IsMetricsConfigured ? SuccessMessage : FailureMessage);

            Console.Write("Configuring logging...");

            applicationData.IsLoggingConfigured = observabilityConfig.ConfigureLogging(serviceProvider);

            Console.WriteLine(applicationData.IsLoggingConfigured ? SuccessMessage : FailureMessage);
        }
        else
        {
            Console.WriteLine("Observability not available!");
        }
    }

    /// <summary>
    /// Start application or client or test mode
    /// </summary>
    /// <param name="args">Arguments</param>
    /// <param name="runInDocker">Run in docker?</param>
    /// <param name="telemetryClient">Telemetry client</param>
    /// <returns>Whether the telemetry reception could not be started</returns>
    private static bool StartProgram(string[] args, bool runInDocker, TelemetryClient telemetryClient)
    {
        var hasError = false;

        if (args.Length == 0)
        {
            hasError = StartApplication(telemetryClient, runInDocker);
        }
        else if (args.Length > 1)
        {
            // Test mode
            StartTest(telemetryClient, args[0], args[1]);
        }
        else
        {
            Console.WriteLine("Usage:");
            Console.WriteLine("  Without parameters: running the client, wait receiving data packets from F1 2019 or 202x");
            Console.WriteLine("  Possible parameters:");
            Console.WriteLine("      --test [path]");
            Console.WriteLine("        Read files from folder");
        }

        if (runInDocker)
        {
            if (hasError == false)
            {
                var task = Task.Run(() => Thread.Sleep(Timeout.Infinite));

                task.Wait();
            }
        }
        else
        {
            Console.WriteLine("Press any key to exit!");

            Console.ReadKey();
        }

        return hasError;
    }

    /// <summary>
    /// Start the application in container or normal mode
    /// </summary>
    /// <param name="telemetryClient">Telemetry client</param>
    /// <param name="runInDocker">Container mode?</param>
    /// <returns>Error?</returns>
    private static bool StartApplication(TelemetryClient telemetryClient, bool runInDocker)
    {
        var hasError = false;

        if (runInDocker)
        {
            Console.WriteLine("Runs in docker...");
        }
        else
        {
            Console.WriteLine("Runs on local machine...");
        }

        _useLogging = ConfigurePacketLogging(telemetryClient, runInDocker, Environment.GetEnvironmentVariable("F1SERVER_RUN_TELEMETRY_LOGGING"), PacketLoggingRoot);

        var result = telemetryClient.StartReceiving();

        if (result == true)
        {
            Console.WriteLine("Start receiving...");
        }
        else
        {
            Console.WriteLine("Error start receiving");
            Console.WriteLine(telemetryClient.LastError);

            hasError = true;
        }

        return hasError;
    }

    /// <summary>
    /// Start test
    /// </summary>
    /// <param name="telemetryClient">Telemetry client</param>
    /// <param name="parameter">Commandline parameter</param>
    /// <param name="sourceDirectory">Source directory</param>
    private static void StartTest(TelemetryClient telemetryClient, string parameter, string sourceDirectory)
    {
        if (parameter.Equals("--test", StringComparison.OrdinalIgnoreCase) && Directory.Exists(sourceDirectory))
        {
            var subDirectories = Directory.EnumerateDirectories(sourceDirectory).ToList();

            if (subDirectories.Count == 0)
            {
                subDirectories = [sourceDirectory];
            }

            foreach (var subDirectory in subDirectories)
            {
                AnalyzeFiles(telemetryClient, subDirectory);
            }
        }
    }

    /// <summary>
    /// Analyze files in given directory
    /// </summary>
    /// <param name="telemetryClient">Telemetry client</param>
    /// <param name="directory">Directory</param>
    private static void AnalyzeFiles(TelemetryClient telemetryClient, string directory)
    {
        var files = Directory.GetFiles(directory, "packet-*", SearchOption.AllDirectories)
                             .Select(obj => new
                                            {
                                                fileName = obj,
                                                fInfo = new FileInfo(obj)
                                            })
                             .OrderBy(f => f.fInfo.Name)
                             .ToList();

        if (files.Count > 0)
        {
            foreach (var file in files)
            {
                try
                {
                    Console.WriteLine($"Analyzing file: {file.fInfo.FullName}");

                    var content = File.ReadAllBytes(file.fileName);

                    telemetryClient.ReceiveDataFromFile(content);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Exception] Error analyzing file {file.fInfo.Name} => {ex}");
                }
            }
        }
        else
        {
            Console.WriteLine("No files found!");
        }
    }

    /// <summary>
    /// New packet received
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="packetReceivedEventArgs">Event argument</param>
    private static void OnPacketReceived(object? sender, PacketReceivedEventArgs packetReceivedEventArgs)
    {
        if (packetReceivedEventArgs.GameVersion != _currentGameVersion)
        {
            _currentGameVersion = packetReceivedEventArgs.GameVersion;

            Console.WriteLine($"F1 {packetReceivedEventArgs.GameVersion} ({packetReceivedEventArgs.ProductVersion}) started...");
        }

        if (packetReceivedEventArgs.SessionId != _currentSessionId)
        {
            _currentSessionId = packetReceivedEventArgs.SessionId;

            Console.WriteLine($"Session switched to: {_currentSessionId}");
        }
    }

    /// <summary>
    /// Output statistics
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="statistics">Statistic data</param>
    private static void OnStatisticsOutput(object? sender, TelemetryStatistics statistics)
    {
        WriteStatistics(statistics, _useLogging);
    }

    /// <summary>
    /// Connection status changed
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="connectionStatus">Event argument</param>
    private static void OnConnectionStatusChanged(object? sender, bool connectionStatus)
    {
        if (connectionStatus == false)
        {
            Console.Clear();
            Console.WriteLine("Listening for telemetry data...");
        }
    }

    /// <summary>
    /// Error while processing a received packet
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="processingError">Error text</param>
    private static void OnProcessingError(object? sender, string? processingError)
    {
        if (string.IsNullOrWhiteSpace(processingError) == false)
        {
            Console.WriteLine($"Processing error occurred: {processingError}");
        }
    }

    #endregion // Methods
}