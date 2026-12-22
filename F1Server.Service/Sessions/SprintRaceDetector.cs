using F1Server.Core.Enumerations;
using F1Server.Data.ViewData;

namespace F1Server.Service.Sessions;

/// <summary>
/// Marks the races of sessions that are sprint races
/// </summary>
public static class SprintRaceDetector
{
    #region Static methods

    /// <summary>
    /// Marks the races among the given sessions that are sprint races
    /// </summary>
    /// <param name="sessions">Sessions whose session type is adjusted</param>
    /// <param name="finishedSessions">Finished sessions the sprint rules are decided on</param>
    public static void MarkSprintRaces(IReadOnlyList<SessionViewData> sessions, IReadOnlyCollection<SessionViewData> finishedSessions)
    {
        var groups = finishedSessions.GroupBy(s => (s.TrackId, s.GameVersionId))
                                     .ToDictionary(g => g.Key, g => g.ToList());

        // Decide every race on the stored types before any type is changed
        var sprintRaces = sessions.Where(s => s.SessionType == SessionType.Race
                                              && groups.TryGetValue((s.TrackId, s.GameVersionId), out var group)
                                              && IsSprintRace(s, group))
                                  .ToList();

        foreach (var sprintRace in sprintRaces)
        {
            sprintRace.SessionType = SessionType.Sprint;
        }
    }

    /// <summary>
    /// Decides whether a race is a sprint race
    /// </summary>
    /// <param name="race">Race to decide on</param>
    /// <param name="group">Finished sessions of the same track and game version</param>
    /// <returns><c>true</c> when the finished session directly before the race is a sprint shootout, or a race 2 follows it with no other race between them</returns>
    private static bool IsSprintRace(SessionViewData race, List<SessionViewData> group)
    {
        var previousSession = group.Where(s => s.SessionDbId < race.SessionDbId)
                                   .MaxBy(s => s.SessionDbId);

        if (previousSession?.SessionType is >= SessionType.SprintShootout1 and <= SessionType.OneShotSprintShootout)
        {
            return true;
        }

        var nextRaceIds = group.Where(s => s.SessionDbId > race.SessionDbId && s.SessionType == SessionType.Race)
                               .Select(s => s.SessionDbId)
                               .ToList();
        var nextRaceId = nextRaceIds.Count == 0 ? long.MaxValue : nextRaceIds.Min();

        return group.Any(s => s.SessionType == SessionType.Race2
                              && s.SessionDbId > race.SessionDbId
                              && s.SessionDbId < nextRaceId);
    }

    #endregion // Static methods
}