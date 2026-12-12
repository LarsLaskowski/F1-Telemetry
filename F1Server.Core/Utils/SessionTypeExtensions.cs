using F1Server.Core.Enumerations;

namespace F1Server.Core.Utils;

/// <summary>
/// Extension methods for <see cref="SessionType"/>
/// </summary>
public static class SessionTypeExtensions
{
    #region Methods

    /// <summary>
    /// Is the session type a race session the game sends (<see cref="SessionType.Race"/>, <see cref="SessionType.Race2"/>, <see cref="SessionType.Race3"/>)?
    /// <see cref="SessionType.Sprint"/>, a classification of view data only, is intentionally not included
    /// </summary>
    /// <param name="sessionType">Session type</param>
    /// <returns>Is race session?</returns>
    public static bool IsRace(this SessionType sessionType)
    {
        return sessionType is SessionType.Race
                           or SessionType.Race2
                           or SessionType.Race3;
    }

    #endregion // Methods
}