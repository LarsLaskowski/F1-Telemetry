using System.Collections.Concurrent;
using System.Diagnostics;

using OpenTelemetry;

namespace F1Server.Tests.Observability;

/// <summary>
/// Activity processor recording the source names of all ended activities, so a test can check which sources a tracer
/// provider records
/// </summary>
public sealed class RecordingActivityProcessor : BaseProcessor<Activity>
{
    #region Fields

    /// <summary>
    /// Source names of the ended activities in the order they ended
    /// </summary>
    private readonly ConcurrentQueue<string> _sourceNames = new();

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Source names of the ended activities in the order they ended
    /// </summary>
    public IReadOnlyCollection<string> SourceNames => [.. _sourceNames];

    #endregion // Properties

    #region BaseProcessor

    /// <inheritdoc/>
    public override void OnEnd(Activity data)
    {
        _sourceNames.Enqueue(data.Source.Name);
    }

    #endregion // BaseProcessor
}