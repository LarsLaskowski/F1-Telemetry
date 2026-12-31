using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

using F1Server.Tests.Data;

namespace F1Server.Tests;

/// <summary>
/// Tests of <see cref="Program.Main"/> in the container when the telemetry ports cannot be opened
/// </summary>
[TestClass]
public class ServerProgramTelemetryPortTests
{
    #region Constants

    /// <summary>
    /// UDP port <see cref="Program.Main"/> receives the telemetry on
    /// </summary>
    private const int TelemetryPort = 20777;

    #endregion // Constants

    #region Properties

    /// <summary>
    /// Context of the running test
    /// </summary>
    public TestContext TestContext { get; set; } = null!;

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates the environment of a container without database, web interface, packet logging, live telemetry and
    /// observability
    /// </summary>
    /// <returns>Environment variables</returns>
    private static Dictionary<string, string?> CreateContainerVariables()
    {
        return new Dictionary<string, string?>
               {
                   ["DOTNET_RUNNING_IN_CONTAINER"] = "true",
                   ["F1SERVER_DB_HOST"] = null,
                   ["F1SERVER_DB_NAME"] = null,
                   ["F1SERVER_WEB"] = null,
                   ["F1SERVER_RUN_TELEMETRY_LOGGING"] = null,
                   ["F1SERVER_OTLP_TARGET"] = null,
                   ["F1SERVER_OTLP_URL"] = null,
                   ["F1SERVER_OTLP_TRACES_URL"] = null,
                   ["F1SERVER_OTLP_METRICS_URL"] = null,
                   ["F1SERVER_OTLP_LOGGING_URL"] = null,
                   ["F1SERVER_TELEMETRY_HOST"] = null,
                   ["F1SERVER_TELEMETRY_BUCKET"] = null,
                   ["F1SERVER_TELEMETRY_ORGANIZATION"] = null,
                   ["F1SERVER_TELEMETRY_TOKEN"] = null
               };
    }

    /// <summary>
    /// Runs <see cref="Program.Main"/> while the telemetry port is held; it has to be held for the whole call, since
    /// the program never returns in the container once its ports are open
    /// </summary>
    /// <param name="variables">Environment variables of the run</param>
    /// <param name="output">Captured standard output</param>
    /// <returns>Exit code of the program</returns>
    private static int RunMainWithPortInUse(IReadOnlyDictionary<string, string?> variables, out string output)
    {
        using (new UdpClient(TelemetryPort))
        {
            return ProgramEnvironment.RunWithEnvironment(variables, () => Program.Main([]), out output, out _);
        }
    }

    /// <summary>
    /// Accepts connections until cancelled and closes each one at once, so that an export fails without waiting
    /// </summary>
    /// <param name="listener">Started listener</param>
    /// <param name="connections">Receives the remote end point of each accepted connection before it is closed</param>
    /// <param name="cancellationToken">Ends the accepting</param>
    /// <returns>Task of the accepting</returns>
    private static async Task CloseConnectionsAsync(TcpListener listener, ConcurrentQueue<EndPoint?> connections, CancellationToken cancellationToken)
    {
        try
        {
            while (cancellationToken.IsCancellationRequested == false)
            {
                using (var client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false))
                {
                    connections.Enqueue(client.Client.RemoteEndPoint);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The test needs no further connections
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that a telemetry port in use ends the program with exit code 1 and the reason is written
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ProgramMainTelemetryPortInUseReturnsOne()
    {
        var variables = CreateContainerVariables();

        var exitCode = RunMainWithPortInUse(variables, out var output);

        Assert.Contains($"Error start receiving{Environment.NewLine}{typeof(SocketException).Namespace}.{nameof(SocketException)}", output, "The failed start and its reason must be written to standard output!");
        Assert.AreEqual(1, exitCode, "A telemetry port in use must end the program with exit code 1!");
    }

    /// <summary>
    /// Test to verify that the pending log records are exported before the program returns for a telemetry port in use
    /// </summary>
    /// <returns>Task of the test</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task ProgramMainTelemetryPortInUseExportsPendingLogs()
    {
        var connections = new ConcurrentQueue<EndPoint?>();

        using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken))
        {
            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();

                var accepting = CloseConnectionsAsync(listener, connections, cancellation.Token);
                var variables = CreateContainerVariables();

                variables["F1SERVER_OTLP_TARGET"] = "3";
                variables["F1SERVER_OTLP_LOGGING_URL"] = $"http://{listener.LocalEndpoint}";

                RunMainWithPortInUse(variables, out _);

                var connectionCount = connections.Count;

                await cancellation.CancelAsync().ConfigureAwait(false);
                await accepting.ConfigureAwait(false);

                Assert.IsGreaterThan(0, connectionCount, "The log records must be exported before the program returns!");
            }
        }
    }

    #endregion // Methods
}