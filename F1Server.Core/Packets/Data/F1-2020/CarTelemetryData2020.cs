using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car telemetry data - F1 2020. The layout is unchanged compared to F1 2019, so every property is
/// inherited from <see cref="CarTelemetryData2019"/>
/// </summary>
public class CarTelemetryData2020 : CarTelemetryData2019, ICarTelemetryData2020;