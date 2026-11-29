using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Session data of F1 2021. Extends the F1 2020 session data by the session links, the pit stop window and the
/// assists
/// </summary>
public class SessionData2021 : SessionData2020, ISessionData2021
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="forecastSamples">Forecast samples</param>
    public SessionData2021(int forecastSamples = 56)
        : base(forecastSamples)
    {
    }

    #endregion // Constructors

    #region ISessionData2021

    /// <inheritdoc/>
    public ForecastAccuracy ForecastAccuracy { get; set; }

    /// <inheritdoc/>
    public ushort AiDifficulty { get; set; }

    /// <inheritdoc/>
    public uint SeasonLinkIdentifier { get; set; }

    /// <inheritdoc/>
    public uint WeekendLinkIdentifier { get; set; }

    /// <inheritdoc/>
    public uint SessionLinkIdentifier { get; set; }

    /// <inheritdoc/>
    public ushort PitStopWindowIdealLap { get; set; }

    /// <inheritdoc/>
    public ushort PitStopWindowLatestLap { get; set; }

    /// <inheritdoc/>
    public ushort PitStopRejoinPosition { get; set; }

    /// <inheritdoc/>
    public bool IsSteeringAssist { get; set; }

    /// <inheritdoc/>
    public BrakingAssist BrakingAssist { get; set; }

    /// <inheritdoc/>
    public GearboxAssist GearboxAssist { get; set; }

    /// <inheritdoc/>
    public bool IsPitAssist { get; set; }

    /// <inheritdoc/>
    public bool IsPitReleaseAssist { get; set; }

    /// <inheritdoc/>
    public bool IsERSAssist { get; set; }

    /// <inheritdoc/>
    public bool IsDRSAssist { get; set; }

    /// <inheritdoc/>
    public DynamicRaceLine DynamicRaceLine { get; set; }

    /// <inheritdoc/>
    public DynamicRaceLineType DynamicRaceLineType { get; set; }

    #endregion // ISessionData2021
}