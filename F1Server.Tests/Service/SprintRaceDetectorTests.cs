using F1Server.Core.Enumerations;
using F1Server.Data.ViewData;
using F1Server.Service.Sessions;

namespace F1Server.Tests.Service;

/// <summary>
/// Contains unit tests verifying that the <see cref="SprintRaceDetector"/> reports a race as sprint race only by the
/// sprint rules, decided on the stored session types of the finished sessions of the same track and game version
/// </summary>
[TestClass]
public class SprintRaceDetectorTests
{
    #region Constants

    /// <summary>
    /// Database id of the track of the sessions under test
    /// </summary>
    private const long TrackId = 11L;

    /// <summary>
    /// Database id of the game version of the sessions under test
    /// </summary>
    private const long GameVersionId = 3L;

    /// <summary>
    /// Database id of another track
    /// </summary>
    private const long OtherTrackId = 12L;

    /// <summary>
    /// Database id of another game version
    /// </summary>
    private const long OtherGameVersionId = 4L;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a session of the track and game version under test
    /// </summary>
    /// <param name="sessionDbId">Database id of the session</param>
    /// <param name="sessionType">Stored type of the session</param>
    /// <returns>Session</returns>
    private static SessionViewData CreateSession(long sessionDbId, SessionType sessionType)
    {
        return CreateSession(sessionDbId, sessionType, TrackId, GameVersionId);
    }

    /// <summary>
    /// Creates a session
    /// </summary>
    /// <param name="sessionDbId">Database id of the session</param>
    /// <param name="sessionType">Stored type of the session</param>
    /// <param name="trackId">Database id of the track of the session</param>
    /// <param name="gameVersionId">Database id of the game version of the session</param>
    /// <returns>Session</returns>
    private static SessionViewData CreateSession(long sessionDbId, SessionType sessionType, long trackId, long gameVersionId)
    {
        return new SessionViewData
               {
                   SessionDbId = sessionDbId,
                   SessionType = sessionType,
                   TrackId = trackId,
                   GameVersionId = gameVersionId
               };
    }

    /// <summary>
    /// Collects the session types of the sessions in their order
    /// </summary>
    /// <param name="sessions">Sessions</param>
    /// <returns>Session types</returns>
    private static List<SessionType> GetSessionTypes(IEnumerable<SessionViewData> sessions)
    {
        return [.. sessions.Select(s => s.SessionType)];
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a race after a finished sprint shootout of the same track and game version is reported as sprint
    /// race, while a race before the shootout stays a race
    /// </summary>
    /// <param name="shootoutType">Type of the sprint shootout</param>
    [TestMethod]
    [TestCategory("AC6")]
    [TestCategory("AC3")]
    [DataRow(SessionType.SprintShootout1)]
    [DataRow(SessionType.SprintShootout2)]
    [DataRow(SessionType.SprintShootout3)]
    [DataRow(SessionType.ShortSprintShootout)]
    [DataRow(SessionType.OneShotSprintShootout)]
    public void SprintRaceDetectorMarkSprintRacesMarksRaceAfterSprintShootout(SessionType shootoutType)
    {
        List<SessionViewData> sessions = [CreateSession(3, SessionType.Race), CreateSession(2, shootoutType), CreateSession(1, SessionType.Race)];

        SprintRaceDetector.MarkSprintRaces(sessions, sessions);

        Assert.AreSequenceEqual(new List<SessionType>
                                {
                                    SessionType.Sprint,
                                    shootoutType,
                                    SessionType.Race
                                },
                                GetSessionTypes(sessions),
                                "Only the race after the sprint shootout should be reported as sprint race!");
    }

    /// <summary>
    /// Verifies that the sprint shootout of an earlier weekend does not mark the race of a later weekend, while the
    /// sprint race of the earlier weekend is still reported as sprint race
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void SprintRaceDetectorMarkSprintRacesKeepsRaceOfLaterWeekend()
    {
        List<SessionViewData> sessions = [
                                             CreateSession(5, SessionType.Race),
                                             CreateSession(4, SessionType.Race2),
                                             CreateSession(3, SessionType.Qualifying3),
                                             CreateSession(2, SessionType.Race),
                                             CreateSession(1, SessionType.SprintShootout1)
                                         ];

        SprintRaceDetector.MarkSprintRaces(sessions, sessions);

        Assert.AreSequenceEqual(new List<SessionType>
                                {
                                    SessionType.Race,
                                    SessionType.Race2,
                                    SessionType.Qualifying3,
                                    SessionType.Sprint,
                                    SessionType.SprintShootout1
                                },
                                GetSessionTypes(sessions),
                                "Only the race of the sprint weekend should be a sprint race, the race of the later weekend must stay a race!");
    }

    /// <summary>
    /// Verifies that a sprint shootout does not mark a race when another finished session lies between them by database
    /// id, independent of the order the sessions are passed in
    /// </summary>
    /// <param name="sessionType">Type of the session between the sprint shootout and the race</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow(SessionType.Practice1)]
    [DataRow(SessionType.Qualifying3)]
    [DataRow(SessionType.Race)]
    [DataRow(SessionType.Race2)]
    [DataRow(SessionType.Race3)]
    public void SprintRaceDetectorMarkSprintRacesKeepsRaceWithSessionAfterSprintShootout(SessionType sessionType)
    {
        var race = CreateSession(4, SessionType.Race);

        // A shootout session stands first and last, so no reliance on the order of the list can pass
        List<SessionViewData> finishedSessions = [
                                                     CreateSession(2, SessionType.SprintShootout2),
                                                     race,
                                                     CreateSession(3, sessionType),
                                                     CreateSession(1, SessionType.SprintShootout1)
                                                 ];

        SprintRaceDetector.MarkSprintRaces([race], finishedSessions);

        Assert.AreEqual(SessionType.Race, race.SessionType, "A sprint shootout must not mark a race when another session lies between them!");
    }

    /// <summary>
    /// Verifies that a race followed by a race 2 without another race between them is reported as sprint race
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void SprintRaceDetectorMarkSprintRacesMarksRaceBeforeRace2()
    {
        List<SessionViewData> sessions = [CreateSession(2, SessionType.Race2), CreateSession(1, SessionType.Race)];

        SprintRaceDetector.MarkSprintRaces(sessions, sessions);

        Assert.AreSequenceEqual(new List<SessionType>
                                {
                                    SessionType.Race2,
                                    SessionType.Sprint
                                },
                                GetSessionTypes(sessions),
                                "The race before the race 2 should be reported as sprint race and the race 2 should keep its type!");
    }

    /// <summary>
    /// Verifies that a race with another race between it and the following race 2 stays a race
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void SprintRaceDetectorMarkSprintRacesKeepsRaceWithRaceBeforeRace2()
    {
        List<SessionViewData> sessions = [CreateSession(1, SessionType.Race)];
        List<SessionViewData> finishedSessions = [CreateSession(3, SessionType.Race2), CreateSession(2, SessionType.Race), CreateSession(1, SessionType.Race)];

        SprintRaceDetector.MarkSprintRaces(sessions, finishedSessions);

        Assert.AreEqual(SessionType.Race, sessions[0].SessionType, "A race with another race before the race 2 should stay a race!");
    }

    /// <summary>
    /// Verifies that sprint shootouts and races 2 of another track or another game version do not mark a race
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void SprintRaceDetectorMarkSprintRacesIgnoresOtherTrackAndGameVersion()
    {
        var race = CreateSession(5, SessionType.Race);

        List<SessionViewData> sessions = [
                                             CreateSession(7, SessionType.Race2, TrackId, OtherGameVersionId),
                                             CreateSession(6, SessionType.Race2, OtherTrackId, GameVersionId),
                                             race,
                                             CreateSession(2, SessionType.SprintShootout1, TrackId, OtherGameVersionId),
                                             CreateSession(1, SessionType.SprintShootout1, OtherTrackId, GameVersionId)
                                         ];

        SprintRaceDetector.MarkSprintRaces(sessions, sessions);

        Assert.AreEqual(SessionType.Race, race.SessionType, "Sessions of another track or game version must not mark a race as sprint race!");
    }

    /// <summary>
    /// Verifies that no session type other than a race is relabelled, even after a sprint shootout
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void SprintRaceDetectorMarkSprintRacesKeepsOtherSessionTypes()
    {
        List<SessionViewData> sessions = [
                                             CreateSession(6, SessionType.Race3),
                                             CreateSession(5, SessionType.Race2),
                                             CreateSession(4, SessionType.Race),
                                             CreateSession(3, SessionType.SprintShootout1),
                                             CreateSession(2, SessionType.Qualifying3),
                                             CreateSession(1, SessionType.Practice1)
                                         ];

        SprintRaceDetector.MarkSprintRaces(sessions, sessions);

        Assert.AreSequenceEqual(new List<SessionType>
                                {
                                    SessionType.Race3,
                                    SessionType.Race2,
                                    SessionType.Sprint,
                                    SessionType.SprintShootout1,
                                    SessionType.Qualifying3,
                                    SessionType.Practice1
                                },
                                GetSessionTypes(sessions),
                                "Only the race should be relabelled, every other session type must be kept!");
    }

    /// <summary>
    /// Verifies that every race is decided on the stored session types, so a race relabelled as sprint race does not
    /// change the decision on an earlier race of the same list
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void SprintRaceDetectorMarkSprintRacesDecidesOnStoredTypes()
    {
        // The list is ordered by the newest session first, as the session list is
        List<SessionViewData> sessions = [CreateSession(3, SessionType.Race2), CreateSession(2, SessionType.Race), CreateSession(1, SessionType.Race)];

        SprintRaceDetector.MarkSprintRaces(sessions, sessions);

        Assert.AreSequenceEqual(new List<SessionType>
                                {
                                    SessionType.Race2,
                                    SessionType.Sprint,
                                    SessionType.Race
                                },
                                GetSessionTypes(sessions),
                                "The race before the race 2 should be a sprint race and the race before it must stay a race!");
    }

    #endregion // Methods
}