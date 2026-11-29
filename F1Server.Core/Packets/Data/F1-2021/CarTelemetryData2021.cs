using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation car telemetry data - F1 2021. Extends the F1 2020 data by the rev lights bit value
/// </summary>
public class CarTelemetryData2021 : CarTelemetryData2020, ICarTelemetryData2021
{
    #region ICarTelemetryData2021

    /// <inheritdoc/>
    public ushort RevLightsBitValue { get; set; }

    #endregion // ICarTelemetryData2021
}