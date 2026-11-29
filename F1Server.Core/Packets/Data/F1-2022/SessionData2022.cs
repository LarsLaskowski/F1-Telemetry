using F1Server.Core.Enumerations;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Session data of F1 2022. Extends the F1 2021 session data by the game mode, rule set, local time of day and
/// session length
/// </summary>
public class SessionData2022 : SessionData2021, ISessionData2022
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="forecastSamples">Forecast samples</param>
    public SessionData2022(int forecastSamples = 56)
        : base(forecastSamples)
    {
    }

    #endregion // Constructors

    #region ISessionData2022

    /// <inheritdoc/>
    public GameMode GameMode { get; set; }

    /// <inheritdoc/>
    public RuleSet RuleSet { get; set; }

    /// <inheritdoc/>
    public uint LocalTimeOfDay { get; set; }

    /// <inheritdoc/>
    public SessionLength SessionLength { get; set; }

    #endregion // ISessionData2022
}