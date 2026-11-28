using F1Server.Core.PacketData;
using F1Server.Data;

namespace F1Server.Service.Runtime;

/// <summary>
/// Creates the snapshots of the live positions from the motion packets. The game sends up to 60 motion packets per
/// second, the snapshots are limited to one every <see cref="PublishInterval"/> seconds of session time, so the
/// clients get about 10 updates per second regardless of the packet rate configured in the game
/// </summary>
internal static class LivePositionsBuilder
{
    #region Constants

    /// <summary>
    /// Minimum session time in seconds between two snapshots
    /// </summary>
    public const float PublishInterval = 0.1f;

    /// <summary>
    /// Tolerance in seconds for packets that arrive slightly before the interval is over, the game does not send the
    /// motion packets at exact intervals and without tolerance every second packet of a 20 Hz stream would be skipped
    /// </summary>
    private const float PublishTolerance = 0.01f;

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Checks whether a new snapshot is due. The session time stops while the game is paused and jumps back after a
    /// flashback, a jump back is published immediately so the cars do not freeze until the old session time is reached again
    /// </summary>
    /// <param name="sessionRuntimeData">Session runtime data</param>
    /// <param name="sessionTime">Session time of the motion packet in seconds</param>
    /// <returns><see langword="true"/> if a snapshot has to be published</returns>
    public static bool IsDue(SessionRuntimeData sessionRuntimeData, float sessionTime)
    {
        var lastSessionTime = sessionRuntimeData.LastLivePositionsSessionTime;

        return lastSessionTime is null
               || sessionTime < lastSessionTime.Value
               || sessionTime - lastSessionTime.Value >= PublishInterval - PublishTolerance;
    }

    /// <summary>
    /// Creates the snapshot of the live positions of all known participants and remembers its session time
    /// </summary>
    /// <param name="motionData">Decoded motion packet</param>
    /// <param name="sessionRuntimeData">Session runtime data</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    /// <returns>Snapshot of the live positions</returns>
    public static LivePositionsData Create(MotionData motionData, SessionRuntimeData sessionRuntimeData, long gameVersionDbId)
    {
        var header = motionData.PacketHeader;
        var carMotionData = motionData.PacketData!.CarMotionData;
        var cars = new List<LiveCarPositionData>(sessionRuntimeData.Participants.Count);

        // Only cars with participant data are sent, the remaining entries of the motion packet are empty slots
        foreach (var participant in sessionRuntimeData.Participants.Values.Where(participant => participant.ArrayIndex < carMotionData.Length)
                                                                          .OrderBy(participant => participant.ArrayIndex))
        {
            var carMotion = carMotionData[participant.ArrayIndex];

            if (float.IsFinite(carMotion.WorldPositionX) == false
                || float.IsFinite(carMotion.WorldPositionZ) == false)
            {
                continue;
            }

            cars.Add(new LiveCarPositionData
                     {
                         ArrayIndex = participant.ArrayIndex,
                         DriverName = participant.DriverName ?? string.Empty,
                         TeamName = participant.TeamName ?? string.Empty,
                         CarNumber = participant.CarNumber,
                         CarPosition = participant.LiveData?.CarPosition ?? 0,
                         DriverStatus = participant.CurrentStatus,
                         IsPlayer = participant.ArrayIndex == header.PlayerCarIndex,
                         PositionX = carMotion.WorldPositionX,
                         PositionZ = carMotion.WorldPositionZ
                     });
        }

        sessionRuntimeData.LastLivePositionsSessionTime = header.SessionTime;

        return new LivePositionsData
               {
                   SessionDbId = sessionRuntimeData.SessionDbId,
                   TrackDbId = sessionRuntimeData.TrackDbId,
                   GameVersionDbId = gameVersionDbId,
                   SessionTime = header.SessionTime,
                   FrameIdentifier = header.FrameIdentifier,
                   Cars = cars
               };
    }

    #endregion // Methods
}