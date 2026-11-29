using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car telemetry data - F1 2022. The layout is unchanged compared to F1 2021, so every property is
/// inherited from <see cref="CarTelemetryData2021"/>
/// </summary>
public class CarTelemetryData2022 : CarTelemetryData2021, ICarTelemetryData2022;