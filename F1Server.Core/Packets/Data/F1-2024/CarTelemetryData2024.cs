using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car telemetry data - F1 2024. The layout is unchanged compared to F1 2023, so every property is
/// inherited from <see cref="CarTelemetryData2023"/>
/// </summary>
public class CarTelemetryData2024 : CarTelemetryData2023, ICarTelemetryData2024;