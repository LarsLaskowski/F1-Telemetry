using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Session data of F1 2023. Extends the F1 2022 session data by the units and the safety car and red flag counters
/// </summary>
public class SessionData2023 : SessionData2022, ISessionData2023
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="forecastSamples">Forecast samples</param>
    public SessionData2023(int forecastSamples = 56)
        : base(forecastSamples)
    {
    }

    #endregion // Constructors

    #region ISessionData2023

    /// <inheritdoc/>
    public SpeedUnits SpeedUnit { get; set; }

    /// <inheritdoc/>
    public TemperatureUnits TemperatureUnit { get; set; }

    /// <inheritdoc/>
    public SpeedUnits SpeedUnitSecondaryPlayer { get; set; }

    /// <inheritdoc/>
    public TemperatureUnits TemperatureUnitSecondaryPlayer { get; set; }

    /// <inheritdoc/>
    public uint SafetyCarPeriods { get; set; }

    /// <inheritdoc/>
    public uint VirtualSafetyCarPeriods { get; set; }

    /// <inheritdoc/>
    public uint RedFlags { get; set; }

    #endregion // ISessionData2023
}