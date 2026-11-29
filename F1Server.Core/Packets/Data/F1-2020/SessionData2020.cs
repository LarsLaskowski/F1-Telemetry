using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Session data of F1 2020. Extends the F1 2019 session data by the weather forecast
/// </summary>
public class SessionData2020 : SessionData2019, ISessionData2020
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="forecastSamples">Forecast samples</param>
    public SessionData2020(int forecastSamples = 20)
    {
        WeatherForecastSamples = new WeatherForecastSample[forecastSamples];
    }

    #endregion // Constructors

    #region ISessionData2020

    /// <inheritdoc/>
    public ushort NumberWeatherForecastSamples { get; set; }

    /// <inheritdoc/>
    public WeatherForecastSample[] WeatherForecastSamples { get; }

    #endregion // ISessionData2020
}