using System.Collections.Concurrent;

namespace F1Server.Tests.Data;

/// <summary>
/// Time provider that records the due time of each timer requested from it and fires the timer without waiting, so a
/// test sees which delays a component asks for without waiting for them
/// </summary>
public sealed class ImmediateTimeProvider : TimeProvider
{
    #region Fields

    /// <summary>
    /// Due times of the requested timers in the order they were requested
    /// </summary>
    private readonly ConcurrentQueue<TimeSpan> _requestedDelays = new();

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Due times of the requested timers in the order they were requested
    /// </summary>
    public IReadOnlyCollection<TimeSpan> RequestedDelays => [.. _requestedDelays];

    #endregion // Properties

    #region TimeProvider

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        _requestedDelays.Enqueue(dueTime);

        return new ImmediateTimer(callback, state);
    }

    #endregion // TimeProvider
}