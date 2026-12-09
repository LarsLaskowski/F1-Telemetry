using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace F1Server.Tests.Data;

/// <summary>
/// Logger enabled for every level that records the event ids of all written log records, so a test can check which
/// records a component wrote; safe to use from the background tasks of the component
/// </summary>
public sealed class RecordingLogger : ILogger
{
    #region Fields

    /// <summary>
    /// Event names of the written log records in the order they were written
    /// </summary>
    private readonly ConcurrentQueue<string?> _eventNames = new();

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Event names of the written log records in the order they were written
    /// </summary>
    public IReadOnlyCollection<string?> EventNames => [.. _eventNames];

    #endregion // Properties

    #region ILogger

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _eventNames.Enqueue(eventId.Name);
    }

    #endregion // ILogger
}