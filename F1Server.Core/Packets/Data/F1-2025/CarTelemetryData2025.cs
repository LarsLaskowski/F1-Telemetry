using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car telemetry data - F1 2025. The layout is unchanged compared to F1 2024, so every property is
/// inherited from <see cref="CarTelemetryData2024"/>
/// </summary>
public class CarTelemetryData2025 : CarTelemetryData2024, ICarTelemetryData2025;