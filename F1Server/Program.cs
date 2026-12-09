using System.Runtime.CompilerServices;

using F1Server.Core;
using F1Server.Core.EventArgs;
using F1Server.Core.Interfaces;
using F1Server.Data;
using F1Server.Observability;
using F1Server.Service;
using F1Server.Telemetry;
using F1Server.WebApi;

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
    #region Fields

    private static int _currentGameVersion;
    private static ulong _currentSessionId;
    private static bool _useLogging;

    #endregion // Fields

    #region Methods

    // Skeleton: removed with the implementation
#pragma warning disable RH2003

    /// <summary>
    /// Main entry point
    /// </summary>
    /// <param name="args">Command line arguments</param>
    /// <returns>The process exit code</returns>
    public static int Main(string[] args)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003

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

    // Skeleton: removed with the implementation
#pragma warning disable RH2003

    /// <summary>
    /// Reads and outputs the database configuration from the environment variables
    /// </summary>
    /// <returns>The state of the database configuration</returns>
    internal static DatabaseConfigurationState CheckDatabaseConfiguration()
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003

    // Skeleton: removed with the implementation
#pragma warning disable RH2003

    /// <summary>
    /// Reads and outputs the web interface configuration from the environment variables
    /// </summary>
    /// <param name="hasDatabase">Whether a usable database configuration exists</param>
    /// <returns>Whether the web interface should be activated</returns>
    internal static bool CheckWebConfiguration(bool hasDatabase)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003

    // Skeleton: removed with the implementation
#pragma warning disable RH2003

    /// <summary>
    /// Writes the database start-up failure to the standard error output
    /// </summary>
    /// <param name="lastError">Error text of the failed start-up</param>
    internal static void WriteDatabaseStartupFailure(string? lastError)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003

    // Skeleton: removed with the implementation
#pragma warning disable RH2003

    /// <summary>
    /// Flushes and shuts down the observability providers
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    internal static void ShutdownObservability(IServiceProvider serviceProvider)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003

    // Skeleton: removed with the implementation
#pragma warning disable S1144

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

        // A packet analyzer reuses its transformations and is therefore stateful, every consumer gets its own instance
        services.AddTransient<PacketAnalyzer>();

        // The startup project wires the transport layer, so the service layer only depends on the abstraction
        services.AddSingleton<IWebHosting, WebHosting>();

        services.AddOpenTelemetry();

        return services.BuildServiceProvider();
    }
#pragma warning restore S1144

    // Skeleton: removed with the implementation
#pragma warning disable S1144

    /// <summary>
    /// Check whether telemetry is enabled
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    private static void CheckObservability(IServiceProvider serviceProvider)
    {
        var otlpTracesEndpoint = Environment.GetEnvironmentVariable("F1SERVER_OTLP_TRACES_URL");
        var otlpMetricsEndpoint = Environment.GetEnvironmentVariable("F1SERVER_OTLP_METRICS_URL");
        var otlpLoggingEndpoint = Environment.GetEnvironmentVariable("F1SERVER_OTLP_LOGGING_URL");

        // If no set, check the old environment variable
        if (string.IsNullOrEmpty(otlpTracesEndpoint))
        {
            otlpTracesEndpoint = Environment.GetEnvironmentVariable("F1SERVER_OTLP_URL");
        }

        var observabilityConfig = serviceProvider.GetRequiredService<Observability.ObservabilityConfiguration>();
        var applicationData = serviceProvider.GetRequiredService<F1ServerApplicationData>();

        var isSucceeded = int.TryParse(Environment.GetEnvironmentVariable("F1SERVER_OTLP_TARGET"), out var telemetryTarget)
                          && (string.IsNullOrEmpty(otlpTracesEndpoint) == false
                              || string.IsNullOrEmpty(otlpMetricsEndpoint) == false
                              || string.IsNullOrEmpty(otlpLoggingEndpoint) == false);

        if (isSucceeded
            && applicationData != null)
        {
            Console.WriteLine("Observability enabled:");
            Console.WriteLine("   Target          : " + (TracingTarget)telemetryTarget);
            Console.WriteLine("   Traces endpoint : " + otlpTracesEndpoint);
            Console.WriteLine("   Metrics endpoint: " + otlpMetricsEndpoint);
            Console.WriteLine("   Logging endpoint: " + otlpLoggingEndpoint);

            observabilityConfig.ConfigureObservability(otlpTracesEndpoint, otlpMetricsEndpoint, otlpLoggingEndpoint, (TracingTarget)telemetryTarget);

            Console.Write("Configuring tracing...");

            applicationData.IsTracingConfigured = observabilityConfig.ConfigureTracing();

            Console.WriteLine(applicationData.IsTracingConfigured ? "successfully!" : "failed!");

            Console.Write("Configuring metrics...");

            applicationData.IsMetricsConfigured = observabilityConfig.ConfigureMetrics(serviceProvider);

            Console.WriteLine(applicationData.IsMetricsConfigured ? "successfully!" : "failed!");

            Console.Write("Configuring logging...");

            applicationData.IsLoggingConfigured = observabilityConfig.ConfigureLogging(serviceProvider);

            Console.WriteLine(applicationData.IsLoggingConfigured ? "successfully!" : "failed!");
        }
        else
        {
            Console.WriteLine("Observability not available!");
        }
    }
#pragma warning restore S1144

    // Skeleton: removed with the implementation
#pragma warning disable S1144

    /// <summary>
    /// Configures telemetry settings for the application based on environment variables
    /// </summary>
    /// <param name="serviceProvider">The <see cref="IServiceProvider"/> instance used to resolve the <see cref="TelemetryConfiguration"/> service</param>
    private static void CheckTelemetry(IServiceProvider serviceProvider)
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

            Console.WriteLine(telemetryConfig.SetConfigurationData(telemetryHost, telemetryBucket, telemetryOrg, telemetryToken) ? "successfully!" : "failed!");

            Console.WriteLine($"   Host        : {telemetryHost}");
            Console.WriteLine($"   Bucket      : {telemetryBucket}");
            Console.WriteLine($"   Organization: {telemetryOrg}");
            Console.WriteLine("   Token:      : available");
        }
        else
        {
            Console.WriteLine("Live telemetry not available!");
        }
    }
#pragma warning restore S1144

    // Skeleton: removed with the implementation
#pragma warning disable S1144

    /// <summary>
    /// Start application or client or test mode
    /// </summary>
    /// <param name="args">Arguments</param>
    /// <param name="runInDocker">Run in docker?</param>
    /// <param name="telemetryClient">Telemetry client</param>
    private static void StartProgram(string[] args, bool runInDocker, TelemetryClient telemetryClient)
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
    }
#pragma warning restore S1144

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

            if (Environment.GetEnvironmentVariable("F1SERVER_RUN_TELEMETRY_LOGGING") == "true")
            {
                Console.WriteLine("Activating telemetry logging");

                telemetryClient.UsePacketLogging = true;

                _useLogging = true;

                if (Directory.Exists("/var/f1-telemetry") == true)
                {
                    telemetryClient.PacketLoggingPath = "/var/f1-telemetry/#Version/#Session/#PacketType";
                    telemetryClient.PacketLoggingProtocolName = "/var/f1-telemetry/#Version/#Session/received-packets.log";

                    Console.WriteLine($"Set logging path to {telemetryClient.PacketLoggingPath}");
                }
            }
            else
            {
                Console.WriteLine("Logging is not enabled!");
            }
        }
        else
        {
            Console.WriteLine("Runs on local machine...");

            telemetryClient.UsePacketLogging = Environment.GetEnvironmentVariable("F1SERVER_RUN_TELEMETRY_LOGGING") == "true";
            telemetryClient.PacketLoggingPath = @"---path to directory---\#Version\#Session\#PacketType";
        }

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

    // Skeleton: removed with the implementation
#pragma warning disable S1144,S1172

    /// <summary>
    /// Output statistics
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="statistics">Statistic data</param>
    private static void OnStatisticsOutput(object? sender, TelemetryStatistics statistics)
    {
        WriteStatistics(statistics, _useLogging);
    }
#pragma warning restore S1144,S1172

    // Skeleton: removed with the implementation
#pragma warning disable S1144,S1172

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
#pragma warning restore S1144,S1172

    // Skeleton: removed with the implementation
#pragma warning disable S1144,S1172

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
#pragma warning restore S1144,S1172

    #endregion // Methods
}