using System.Reflection;

namespace F1Server.Observability;

/// <summary>
/// Provides the identity of the F1-Telemetry service, used for the startup output and as OpenTelemetry resource attributes
/// </summary>
public static class ServiceInformation
{
    #region Constants

    /// <summary>
    /// Name of the service
    /// </summary>
    public const string ServiceName = "F1-Telemetry";

    #endregion // Constants

    #region Properties

    /// <summary>
    /// Version of the service. Release builds receive it from the vX.Y.Z git tag, local builds report the placeholder version
    /// </summary>
    public static string ServiceVersion { get; } = typeof(ServiceInformation).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;

    #endregion // Properties
}