using F1Server.Core;
using F1Server.Data;
using F1Server.Service;
using F1Server.Telemetry;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests;

/// <summary>
/// Tests of the packet logging configuration in <see cref="Program"/>
/// </summary>
[TestClass]
public class ServerProgramPacketLoggingTests
{
    #region Constants

    /// <summary>
    /// Console line written when the packet logging is switched on
    /// </summary>
    private const string ActivatingLine = "Activating telemetry logging";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a telemetry client with a service provider providing the services it needs
    /// </summary>
    /// <param name="serviceProvider">Service provider the client uses, to be disposed by the caller</param>
    /// <returns>Telemetry client</returns>
    private static TelemetryClient CreateTelemetryClient(out ServiceProvider serviceProvider)
    {
        var services = new ServiceCollection();

        services.AddSingleton(new F1ServerApplicationData());
        services.AddSingleton(new PacketAnalyzer());
        services.AddSingleton(new TelemetryConfiguration());

        serviceProvider = services.BuildServiceProvider();

        return new TelemetryClient(serviceProvider, false, false);
    }

    /// <summary>
    /// Calls the logging configuration with a fresh telemetry client and captures the console output
    /// </summary>
    /// <param name="runInDocker">Whether the application runs in the container</param>
    /// <param name="loggingSetting">Value of the logging setting</param>
    /// <param name="loggingRoot">Root directory of the packet logs</param>
    /// <param name="usePacketLogging">Packet logging flag of the client afterwards</param>
    /// <param name="loggingPath">Packet logging path of the client afterwards</param>
    /// <param name="protocolName">Packet logging protocol name of the client afterwards</param>
    /// <param name="output">Captured console output</param>
    /// <returns>Result of the configuration</returns>
    private static bool InvokeConfigurePacketLogging(bool runInDocker,
                                                     string? loggingSetting,
                                                     string loggingRoot,
                                                     out bool usePacketLogging,
                                                     out string loggingPath,
                                                     out string protocolName,
                                                     out string output)
    {
        var originalOut = Console.Out;

        using (var telemetryClient = CreateTelemetryClient(out var serviceProvider))
        {
            using (serviceProvider)
            {
                try
                {
                    using (var writer = new StringWriter())
                    {
                        Console.SetOut(writer);

                        var result = Program.ConfigurePacketLogging(telemetryClient, runInDocker, loggingSetting, loggingRoot);

                        output = writer.ToString();
                        usePacketLogging = telemetryClient.UsePacketLogging;
                        loggingPath = telemetryClient.PacketLoggingPath;
                        protocolName = telemetryClient.PacketLoggingProtocolName;

                        return result;
                    }
                }
                finally
                {
                    Console.SetOut(originalOut);
                }
            }
        }
    }

    /// <summary>
    /// Splits the console output into its non-empty lines
    /// </summary>
    /// <param name="output">Console output</param>
    /// <returns>Lines</returns>
    private static string[] GetLines(string output)
    {
        return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Creates a new existing temporary directory
    /// </summary>
    /// <returns>Path of the directory</returns>
    private static string CreateRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        return root;
    }

    /// <summary>
    /// Asserts that the logging stayed off with both paths empty
    /// </summary>
    /// <param name="result">Result of the configuration</param>
    /// <param name="usePacketLogging">Packet logging flag of the client</param>
    /// <param name="loggingPath">Packet logging path of the client</param>
    /// <param name="protocolName">Packet logging protocol name of the client</param>
    private static void AssertLoggingOff(bool result, bool usePacketLogging, string loggingPath, string protocolName)
    {
        Assert.IsFalse(result, "The configuration must report that logging is off!");
        Assert.IsFalse(usePacketLogging, "The packet logging must stay off!");
        Assert.AreEqual(string.Empty, loggingPath, "The logging path must stay empty!");
        Assert.AreEqual(string.Empty, protocolName, "The protocol name must stay empty!");
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Test to verify that the packet logging is switched on in the container with an existing root directory
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ProgramConfigurePacketLoggingInContainerWithDirectorySetsLoggingPaths()
    {
        var root = CreateRoot();

        try
        {
            var result = InvokeConfigurePacketLogging(true, "true", root, out var usePacketLogging, out var loggingPath, out var protocolName, out var output);

            var expectedPath = $"{root}/#Version/#Session/#PacketType";

            Assert.IsTrue(result, "The configuration must report that logging is on!");
            Assert.IsTrue(usePacketLogging, "The packet logging must be switched on!");
            Assert.AreEqual(expectedPath, loggingPath, "Wrong packet logging path!");
            Assert.AreEqual($"{root}/#Version/#Session/received-packets.log", protocolName, "Wrong protocol name!");
            Assert.AreSequenceEqual(GetLines(output), [ActivatingLine, $"Set logging path to {expectedPath}"], "Wrong console output!");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    /// Test to verify that the packet logging is refused outside the container when it is asked for
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ProgramConfigurePacketLoggingOutsideContainerWithSettingRefusesLogging()
    {
        var root = CreateRoot();

        try
        {
            var result = InvokeConfigurePacketLogging(false, "true", root, out var usePacketLogging, out var loggingPath, out var protocolName, out var output);

            AssertLoggingOff(result, usePacketLogging, loggingPath, protocolName);
            Assert.AreSequenceEqual(GetLines(output), ["Telemetry logging is only available in the container!"], "Wrong console output!");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    /// Test to verify that a setting other than exactly true keeps the packet logging off, and what is written
    /// </summary>
    /// <param name="runInDocker">Whether the application runs in the container</param>
    /// <param name="loggingSetting">Value of the logging setting</param>
    /// <param name="expectedLines">Expected number of console lines</param>
    [TestMethod]
    [TestCategory("AC1")]
    [DataRow(true, "false", 1)]
    [DataRow(true, "True", 1)]
    [DataRow(true, "", 1)]
    [DataRow(true, null, 1)]
    [DataRow(false, "false", 0)]
    [DataRow(false, null, 0)]
    public void ProgramConfigurePacketLoggingSettingNotTrueKeepsLoggingOff(bool runInDocker, string? loggingSetting, int expectedLines)
    {
        var root = CreateRoot();

        try
        {
            var result = InvokeConfigurePacketLogging(runInDocker, loggingSetting, root, out var usePacketLogging, out var loggingPath, out var protocolName, out var output);

            var lines = GetLines(output);

            AssertLoggingOff(result, usePacketLogging, loggingPath, protocolName);
            Assert.HasCount(expectedLines, lines, "Wrong number of console lines!");

            if (runInDocker)
            {
                Assert.AreEqual("Logging is not enabled!", lines[0], "Wrong console line!");
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    /// Test to verify that the packet logging stays off in the container when the root directory does not exist
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ProgramConfigurePacketLoggingInContainerWithoutDirectoryKeepsLoggingOff()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        var result = InvokeConfigurePacketLogging(true, "true", root, out var usePacketLogging, out var loggingPath, out var protocolName, out var output);

        AssertLoggingOff(result, usePacketLogging, loggingPath, protocolName);
        Assert.AreSequenceEqual(GetLines(output), [$"Telemetry logging not activated: {root} does not exist!"], "Wrong console output!");
    }

    #endregion // Methods
}