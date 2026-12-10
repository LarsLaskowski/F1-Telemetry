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
        // Skeleton: removed with the implementation
#pragma warning disable RH2003
        throw new NotImplementedException();
#pragma warning restore RH2003
    }

    #endregion // Static methods
}