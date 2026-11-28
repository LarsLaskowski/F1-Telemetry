using System.Diagnostics;

using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Service.Runtime;
using F1Server.Service.Tracks;

using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Process motion packet - feeds the world positions of the cars into the track shape recorder of the session
/// and stores the learned shape as soon as the whole lap is covered and a car crossed the start/finish line afterwards
/// </summary>
internal class MotionProcessor : BaseProcessor
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="serviceProvider">Service provider</param>
    /// <param name="packetHeader">Packet header</param>
    /// <param name="gameInfo">Runtime game information</param>
    public MotionProcessor(IServiceProvider serviceProvider, PacketHeader packetHeader, LiveGameData gameInfo)
        : base(serviceProvider, packetHeader, gameInfo)
    {
        Logger?.LogInformation("MotionProcessor created.");
    }

    #endregion // Constructors

    #region Private methods

    /// <summary>
    /// Stores the learned shape, the recording of the session is finished afterwards even when storing failed,
    /// so a failing database is not hit with every following motion packet
    /// </summary>
    /// <param name="recorder">Recorder with a complete shape</param>
    private void StoreTrackShape(TrackShapeRecorder recorder)
    {
        recorder.IsFinished = true;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            if (TrackShapeStorage.StoreShape(dbFactory, recorder, GameInfo.DbId))
            {
                Logger?.TrackShapeStored(recorder.TrackDbId, recorder.Builder.SampleCount);
            }
            else
            {
                Logger?.TrackShapeNotStored(recorder.TrackDbId);
            }
        }
    }

    #endregion // Private methods

    #region BaseProcessor

    /// <inheritdoc/>
    public override bool Process(object? dataObject, SessionRuntimeData? sessionRuntimeData)
    {
        var isProcessed = true;

        LastException = string.Empty;

        var processStartTimestamp = Stopwatch.GetTimestamp();

        // Motion packets of games before F1 2021 are not decoded, they carry no position to record
        var recorder = sessionRuntimeData?.TrackShapeRecorder;

        if (dataObject is MotionData motionData
            && motionData.PacketData is not null
            && recorder is not null
            && recorder.IsFinished == false)
        {
            try
            {
                recorder.AddMotion(motionData.PacketHeader.FrameIdentifier, motionData.PacketData);

                if (recorder.IsReadyToStore)
                {
                    StoreTrackShape(recorder);
                }
            }
            catch (Exception ex)
            {
                LastException = ex.ToString();

                Logger?.ErrorProcessingMotionPacket(ex);

                isProcessed = false;
            }
        }

        RecordSlowProcessingActivity(nameof(MotionProcessor), Stopwatch.GetElapsedTime(processStartTimestamp), isProcessed);

        return isProcessed;
    }

    #endregion // BaseProcessor
}