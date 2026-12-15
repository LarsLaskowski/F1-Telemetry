using System.Diagnostics;

using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Service.Runtime;
using F1Server.Service.Tracks;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Process motion packet - publishes the live positions of the cars about 10 times per second, feeds the world
/// positions into the track shape recorder of the session and stores the learned shape as soon as the whole lap
/// is covered and a car crossed the start/finish line afterwards
/// </summary>
internal class MotionProcessor : BaseProcessor
{
    #region Fields

    /// <summary>
    /// Application data receiving the snapshots of the live positions
    /// </summary>
    private readonly F1ServerApplicationData _appData;

    #endregion // Fields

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
        _appData = serviceProvider.GetRequiredService<F1ServerApplicationData>();

        Logger?.MotionProcessorCreated();
    }

    #endregion // Constructors

    #region Private methods

    /// <summary>
    /// Publishes a new snapshot of the live positions if the last one is older than the publish interval
    /// </summary>
    /// <param name="motionData">Decoded motion packet</param>
    /// <param name="sessionRuntimeData">Session runtime data of a valid session</param>
    private void PublishLivePositions(MotionData motionData, SessionRuntimeData sessionRuntimeData)
    {
        if (LivePositionsBuilder.IsDue(sessionRuntimeData, motionData.PacketHeader.SessionTime))
        {
            _appData.LivePositions = LivePositionsBuilder.Create(motionData, sessionRuntimeData, GameInfo.DbId);
        }
    }

    /// <summary>
    /// Builds the learned shape in memory and hands it to the background database writer, the recording of the
    /// session is finished afterwards even when the store later fails, so a failing database is not hit with every
    /// following motion packet
    /// </summary>
    /// <param name="recorder">Recorder with a complete shape</param>
    private void StoreTrackShape(TrackShapeRecorder recorder)
    {
        recorder.IsFinished = true;

        var shape = TrackShapeStorage.CreateShape(recorder, GameInfo.DbId);

        if (shape is null)
        {
            Logger?.TrackShapeNotStored(recorder.TrackDbId);
        }
        else
        {
            DatabaseWriter.Enqueue(new StoreTrackShapeJob(shape, Logger));
        }
    }

    #endregion // Private methods

    #region BaseProcessor

    /// <inheritdoc/>
    public override bool Process(object? dataObject, SessionRuntimeData? sessionRuntimeData)
    {
        var isProcessed = true;

        ClearLastException();

        var processStartTimestamp = Stopwatch.GetTimestamp();

        // Motion packets of games before F1 2021 are not decoded, they carry no position to publish or record
        if (dataObject is MotionData motionData
            && motionData.PacketData is not null
            && sessionRuntimeData is not null)
        {
            try
            {
                if (sessionRuntimeData.IsValid)
                {
                    PublishLivePositions(motionData, sessionRuntimeData);
                }

                var recorder = sessionRuntimeData.TrackShapeRecorder;

                if (recorder is not null && recorder.IsFinished == false)
                {
                    recorder.AddMotion(motionData.PacketHeader.FrameIdentifier, motionData.PacketData);

                    if (recorder.IsReadyToStore)
                    {
                        StoreTrackShape(recorder);
                    }
                }
            }
            catch (Exception ex)
            {
                SetLastException(ex);

                Logger?.ErrorProcessingMotionPacket(ex);

                isProcessed = false;
            }
        }

        RecordSlowProcessingActivity(nameof(MotionProcessor), Stopwatch.GetElapsedTime(processStartTimestamp), isProcessed);

        return isProcessed;
    }

    #endregion // BaseProcessor
}