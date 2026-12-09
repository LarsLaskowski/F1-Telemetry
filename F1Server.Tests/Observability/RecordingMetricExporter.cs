using System.Collections.Concurrent;

using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace F1Server.Tests.Observability;

/// <summary>
/// Metric exporter recording the meter names of all exported metrics, so a test can check which meters a meter provider
/// exports
/// </summary>
public sealed class RecordingMetricExporter : BaseExporter<Metric>
{
    #region Fields

    /// <summary>
    /// Meter names of the exported metrics in the order they were exported
    /// </summary>
    private readonly ConcurrentQueue<string> _meterNames = new();

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Meter names of the exported metrics in the order they were exported
    /// </summary>
    public IReadOnlyCollection<string> MeterNames => [.. _meterNames];

    #endregion // Properties

    #region BaseExporter

    /// <inheritdoc/>
    public override ExportResult Export(in Batch<Metric> batch)
    {
        foreach (var metric in batch)
        {
            _meterNames.Enqueue(metric.MeterName);
        }

        return ExportResult.Success;
    }

    #endregion // BaseExporter
}