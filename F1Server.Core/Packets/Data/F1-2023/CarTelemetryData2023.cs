using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car telemetry data - F1 2023. The layout is unchanged compared to F1 2022, so every property is
/// inherited from <see cref="CarTelemetryData2022"/>
/// </summary>
public class CarTelemetryData2023 : CarTelemetryData2022, ICarTelemetryData2023;