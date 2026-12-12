using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace F1Server.Tests.Data;

/// <summary>
/// Typed logger enabled for every level that records the event names of all written log records, for components
/// that take an <see cref="ILogger{TCategoryName}"/>
/// </summary>
/// <typeparam name="T">Category type of the logger</typeparam>
public sealed class TypedRecordingLogger<T> : ILogger<T>
{
    #region Fields

    /// <summary>
    /// Untyped recording logger the records are delegated to
    /// </summary>
    private readonly RecordingLogger _inner = new();

    /// <summary>
    /// Event names with the structured state of the written log records in the order they were written
    /// </summary>
    private readonly ConcurrentQueue<(string? EventName, IReadOnlyList<KeyValuePair<string, object?>> State)> _records = new();

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Event names of the written log records in the order they were written
    /// </summary>
    public IReadOnlyCollection<string?> EventNames => _inner.EventNames;

    /// <summary>
    /// Event names with the structured state (key/value pairs) of the written log records in the order they were written
    /// </summary>
    public IReadOnlyCollection<(string? EventName, IReadOnlyList<KeyValuePair<string, object?>> State)> Records => [.. _records];

    #endregion // Properties

    #region ILogger

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return _inner.BeginScope(state);
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return _inner.IsEnabled(logLevel);
    }

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var values = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];

        _records.Enqueue((eventId.Name, values));
        _inner.Log(logLevel, eventId, state, exception, formatter);
    }

    #endregion // ILogger
}