namespace F1Server.Tests.Data;

/// <summary>
/// Timer that fires its callback once on the thread pool at once, whatever its due time
/// </summary>
public sealed class ImmediateTimer : ITimer
{
    #region Constructor

    /// <summary>
    /// Initializes a new instance of the <see cref="ImmediateTimer"/> class and queues the callback
    /// </summary>
    /// <param name="callback">The callback to invoke</param>
    /// <param name="state">The state passed to the callback</param>
    public ImmediateTimer(TimerCallback callback, object? state)
    {
        ThreadPool.QueueUserWorkItem(_ => callback(state));
    }

    #endregion // Constructor

    #region ITimer

    /// <inheritdoc/>
    public bool Change(TimeSpan dueTime, TimeSpan period)
    {
        return true;
    }

    #endregion // ITimer

    #region IDisposable

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    #endregion // IDisposable

    #region IAsyncDisposable

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    #endregion // IAsyncDisposable
}