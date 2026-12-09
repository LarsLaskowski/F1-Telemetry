using F1Server.Telemetry;

using Microsoft.Extensions.DependencyInjection;

namespace F1Server.Tests;

/// <summary>
/// Class to test the telemetry writer class
/// </summary>
[TestClass]
public class TelemetryWriterTests
{
    #region Static methods

    /// <summary>
    /// Creates a telemetry writer with the given configuration
    /// </summary>
    /// <param name="configuration">Telemetry configuration</param>
    /// <returns>Telemetry writer</returns>
    private static TelemetryWriter CreateWriter(TelemetryConfiguration configuration)
    {
        var services = new ServiceCollection();

        services.AddSingleton(configuration);

        using (var serviceProvider = services.BuildServiceProvider())
        {
            return new TelemetryWriter(serviceProvider);
        }
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// A writer created without a configuration is not configured
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TelemetryWriterIsConfiguredWithoutConfigurationReturnsFalse()
    {
        using (var writer = CreateWriter(new TelemetryConfiguration()))
        {
            Assert.IsFalse(writer.IsConfigured, "A writer without configuration should not be configured!");
            Assert.IsFalse(writer.IsReady, "A writer without configuration should not be ready!");
        }
    }

    /// <summary>
    /// A writer created with a complete configuration is configured
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void TelemetryWriterIsConfiguredWithCompleteConfigurationReturnsTrue()
    {
        var configuration = new TelemetryConfiguration();

        configuration.SetConfigurationData("http://127.0.0.1:1", "bucket", "organization", "token");

        using (var writer = CreateWriter(configuration))
        {
            Assert.IsTrue(writer.IsConfigured, "A writer with a complete configuration should be configured!");
        }
    }

    #endregion // Test methods
}