using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

using F1Server.Core.Interfaces;
using F1Server.Core.Observability;
using F1Server.Core.Packets.Interfaces;

using InfluxDB.Client;
using InfluxDB.Client.Api.Domain;

using Microsoft.Extensions.DependencyInjection;

[assembly: InternalsVisibleToAttribute("F1Server.Tests")]

namespace F1Server.Telemetry;

/// <summary>
/// Provides functionality to write car telemetry data to an InfluxDB instance
/// </summary>
public sealed class TelemetryWriter : ITelemetryWriter, IDisposable
{
    #region Consts

    /// <summary>
    /// Represents the default write capacity limit for the system
    /// </summary>
    private const int WriteCapacity = 1_000;

    /// <summary>
    /// The default format string used for formatting floating-point numbers
    /// </summary>
    private const string DefaultFloatFormat = "0.000";

    #endregion // Consts

    #region Static fields

    /// <summary>
    /// The interval after which the InfluxDB readiness check is repeated while InfluxDB is not ready
    /// </summary>
    internal static readonly TimeSpan ReadinessRetryInterval = TimeSpan.FromSeconds(10);

    #endregion // Static fields

    #region Fields

    /// <summary>
    /// Represents a thread-safe channel used to store strings for writing operations
    /// </summary>
    private readonly Channel<string> _writeChannel;

    /// <summary>
    /// Invariant culture info for formatting numbers
    /// </summary>
    private readonly CultureInfo _cultureInfo;

    /// <summary>
    /// The time provider used for the delay between two readiness checks
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// The InfluxDB client instance used for writing telemetry data
    /// </summary>
    private InfluxDBClient? _influxDBClient;

    private CancellationTokenSource? _ctsWrite;

    #endregion // Fields

    #region Constructor

    /// <summary>
    /// Initializes a new instance of the <see cref="TelemetryWriter"/> class
    /// </summary>
    /// <param name="serviceProvider">The service provider for resolving dependencies</param>
    public TelemetryWriter(IServiceProvider serviceProvider)
    {
        _cultureInfo = CultureInfo.InvariantCulture;

        _timeProvider = serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System;

        _writeChannel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
                                                        {
                                                            SingleReader = true
                                                        });

        Configuration = serviceProvider.GetRequiredService<TelemetryConfiguration>();

        IsConfigured = Configuration.IsConfigured;

        if (Configuration.IsConfigured)
        {
            _influxDBClient = new InfluxDBClient(Configuration.InfluxDbHost, Configuration.Token);

            _ctsWrite = new CancellationTokenSource();

            using (ExecutionContext.SuppressFlow())
            {
                // The InfluxDB readiness check is awaited here instead of blocking the constructor with
                // GetAwaiter().GetResult(); IsReady simply stays false until InfluxDB answers ready, which the
                // Write* methods already treat as "skip write", so no caller needs to change
                var cancellationToken = _ctsWrite.Token;

                Task.Run(() => WaitForReadinessAsync(CheckInfluxReadinessAsync, cancellationToken), cancellationToken);

                Task.Run(() => WriteToInflux(_ctsWrite.Token), _ctsWrite.Token);
            }
        }
    }

    #endregion // Constructor

    #region Properties

    /// <summary>
    /// Gets the telemetry configuration used by this writer
    /// </summary>
    public TelemetryConfiguration Configuration { get; }

    #endregion // Properties

    #region Task methods

    /// <summary>
    /// Repeats the readiness check after <see cref="ReadinessRetryInterval"/> until it returns true and sets <see cref="IsReady"/>
    /// </summary>
    /// <param name="readinessCheck">The check returning true once InfluxDB is ready</param>
    /// <param name="cancellationToken">A token that ends the retries</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    internal async Task WaitForReadinessAsync(Func<Task<bool>> readinessCheck, CancellationToken cancellationToken)
    {
        while (cancellationToken.IsCancellationRequested == false)
        {
            using (var currentActivity = AppActivity.SrvSource.StartActivity("TelemetryWriter"))
            {
                try
                {
                    IsReady = await readinessCheck().ConfigureAwait(false);

                    currentActivity?.SetStatus(IsReady ? ActivityStatusCode.Ok : ActivityStatusCode.Error);
                }
                catch (Exception ex)
                {
                    currentActivity?.SetStatus(ActivityStatusCode.Error);
                    currentActivity?.AddException(ex);
                }
            }

            if (IsReady)
            {
                return;
            }

            try
            {
                await Task.Delay(ReadinessRetryInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Asks InfluxDB whether it is ready
    /// </summary>
    /// <returns>True when InfluxDB answered ready; false when it did not answer ready</returns>
    private async Task<bool> CheckInfluxReadinessAsync()
    {
        var readyTask = _influxDBClient?.ReadyAsync();

        if (readyTask is null)
        {
            return false;
        }

        var ready = await readyTask.ConfigureAwait(false);

        return ready?.Status == Ready.StatusEnum.Ready;
    }

    /// <summary>
    /// Writes data from the internal channel to InfluxDB asynchronously until the channel is completed or the token is cancelled
    /// </summary>
    /// <param name="cancellationToken">A token that can be used to signal the cancellation of the write operation</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    private async Task WriteToInflux(CancellationToken cancellationToken)
    {
        var records = new List<string>(WriteCapacity);

        try
        {
            while (await _writeChannel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (_writeChannel.Reader.TryRead(out var writeData))
                {
                    if (string.IsNullOrEmpty(writeData))
                    {
                        continue;
                    }

                    records.Add(writeData);

                    // If we have reached the write capacity, write the records to InfluxDB
                    if (records.Count == records.Capacity)
                    {
                        await WriteRecordsToInflux(records, cancellationToken).ConfigureAwait(false);

                        records.Clear();
                    }
                }

                // If there are any remaining records after the channel is momentarily empty, write them to InfluxDB
                if (records.Count > 0)
                {
                    await WriteRecordsToInflux(records, cancellationToken).ConfigureAwait(false);

                    records.Clear();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutdown was requested, remaining records are dropped intentionally
        }
    }

    #endregion // Task methods

    #region ITelemetryWriter

    /// <inheritdoc/>
    public bool IsReady { get; private set; }

    /// <inheritdoc/>
    public bool IsConfigured { get; }

    /// <inheritdoc/>
    public void WriteSessionData(ISessionRuntimeData sessionRuntimeData, ILiveDriverData liveDriverData)
    {
        using var currentActivity = AppActivity.SrvSource.StartActivity("TelemetryWriteSessionData");

        if (IsReady)
        {
            var writeData = new StringBuilder(512);

            writeData.Append(_cultureInfo, $"SessionData,session={sessionRuntimeData.CurrentSessionId.ToString(_cultureInfo)},type={sessionRuntimeData.CurrentSessionType.ToString()}");

            var fields = new[]
                         {
                             $"airTemperature={sessionRuntimeData.AirTemperature.ToString(_cultureInfo)}",
                             $"fastestLapTime={sessionRuntimeData.FastestLap.ToString(_cultureInfo)}",
                             $"fastestSector1={sessionRuntimeData.FastestSector1.ToString(_cultureInfo)}",
                             $"fastestSector2={sessionRuntimeData.FastestSector2.ToString(_cultureInfo)}",
                             $"fastestSector3={sessionRuntimeData.FastestSector3.ToString(_cultureInfo)}",
                             $"personalFastestLapTime={liveDriverData.FastestLapTime.ToString(_cultureInfo)}",
                             $"personalFastestSector1={liveDriverData.FastestSector1.ToString(_cultureInfo)}",
                             $"personalFastestSector2={liveDriverData.FastestSector2.ToString(_cultureInfo)}",
                             $"personalFastestSector3={liveDriverData.FastestSector3.ToString(_cultureInfo)}",
                             $"trackTemperature={sessionRuntimeData.TrackTemperature.ToString(_cultureInfo)}"
                         };

            writeData.Append(' ');
            writeData.AppendJoin(',', fields);

            _writeChannel.Writer.TryWrite(writeData.ToString());

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }
    }

    /// <inheritdoc/>
    public void WriteLapData(IIndependentLapData lapData, ILapDataBase lapInfo, ISessionRuntimeData sessionRuntimeData)
    {
        using var currentActivity = AppActivity.SrvSource.StartActivity("TelemetryWriteLapData");

        if (IsReady)
        {
            var writeData = new StringBuilder(512);

            var lapDistance = lapInfo.LapDistance < 0 ? 0 : lapInfo.LapDistance;

            writeData.Append(_cultureInfo, $"LapData,lapNumber={lapInfo.CurrentLapNumber.ToString(_cultureInfo)},session={sessionRuntimeData.CurrentSessionId.ToString(_cultureInfo)},type={sessionRuntimeData.CurrentSessionType.ToString()}");

            var fields = new[]
                         {
                             $"carPosition={lapInfo.CarPosition.ToString(_cultureInfo)}",
                             $"currentLapNumber={lapInfo.CurrentLapNumber.ToString(_cultureInfo)}",
                             $"driverStatus=\"{lapInfo.CurrentDriverStatus}\"",
                             $"gridPosition={lapInfo.GridPosition.ToString(_cultureInfo)}",
                             $"lapDistance={lapDistance.ToString("0.00", _cultureInfo)}",
                             $"lapTime={lapData.CurrentLapTime.ToString(_cultureInfo)}",
                             $"lastLapTime={lapData.LastLapTime.ToString(_cultureInfo)}",
                             $"sector1Time={lapData.Sector1Time.ToString(_cultureInfo)}",
                             $"sector2Time={lapData.Sector2Time.ToString(_cultureInfo)}",
                             $"sector3Time={lapData.Sector3Time.ToString(_cultureInfo)}"
                         };

            writeData.Append(' ');
            writeData.AppendJoin(',', fields);

            _writeChannel.Writer.TryWrite(writeData.ToString());

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }
    }

    /// <inheritdoc/>
    public void WriteCarTelemetry(ICarTelemetryDataBase carTelemetryData, ISessionRuntimeData sessionRuntimeData, int currentLapNumber)
    {
        using var currentActivity = AppActivity.SrvSource.StartActivity("TelemetryWriteCarTelemetry");

        if (IsReady)
        {
            var writeData = new StringBuilder(512);

            writeData.Append(_cultureInfo, $"CarTelemetry,lapNumber={currentLapNumber.ToString(_cultureInfo)},session={sessionRuntimeData.CurrentSessionId.ToString(_cultureInfo)},type={sessionRuntimeData.CurrentSessionType.ToString()}");

            var fields = new[]
                         {
                             $"brake={carTelemetryData.Brake.ToString("0.00", _cultureInfo)}",
                             $"brakeTempFrontLeft={carTelemetryData.BrakesTemperature.FrontLeft.ToString(_cultureInfo)}",
                             $"brakeTempFrontRight={carTelemetryData.BrakesTemperature.FrontRight.ToString(_cultureInfo)}",
                             $"brakeTempRearLeft={carTelemetryData.BrakesTemperature.RearLeft.ToString(_cultureInfo)}",
                             $"brakeTempRearRight={carTelemetryData.BrakesTemperature.RearRight.ToString(_cultureInfo)}",
                             $"engineRPM={carTelemetryData.EngineRPM.ToString(_cultureInfo)}",
                             $"engineTemperature={carTelemetryData.EngineTemperature.ToString(_cultureInfo)}",
                             $"gear={carTelemetryData.Gear.ToString(_cultureInfo)}",
                             $"speed={carTelemetryData.Speed.ToString(_cultureInfo)}",
                             $"throttle={carTelemetryData.Throttle.ToString("0.00", _cultureInfo)}",
                             $"tyreInnerTempFrontLeft={carTelemetryData.TyresInnerTemperature.FrontLeft.ToString(_cultureInfo)}",
                             $"tyreInnerTempFrontRight={carTelemetryData.TyresInnerTemperature.FrontRight.ToString(_cultureInfo)}",
                             $"tyreInnerTempRearLeft={carTelemetryData.TyresInnerTemperature.RearLeft.ToString(_cultureInfo)}",
                             $"tyreInnerTempRearRight={carTelemetryData.TyresInnerTemperature.RearRight.ToString(_cultureInfo)}",
                             $"tyrePressureFrontLeft={carTelemetryData.TyresPressure.FrontLeft.ToString(DefaultFloatFormat, _cultureInfo)}",
                             $"tyrePressureFrontRight={carTelemetryData.TyresPressure.FrontRight.ToString(DefaultFloatFormat, _cultureInfo)}",
                             $"tyrePressureRearLeft={carTelemetryData.TyresPressure.RearLeft.ToString(DefaultFloatFormat, _cultureInfo)}",
                             $"tyrePressureRearRight={carTelemetryData.TyresPressure.RearRight.ToString(DefaultFloatFormat, _cultureInfo)}",
                             $"tyreSurfaceTempFrontLeft={carTelemetryData.TyresSurfaceTemperature.FrontLeft.ToString(_cultureInfo)}",
                             $"tyreSurfaceTempFrontRight={carTelemetryData.TyresSurfaceTemperature.FrontRight.ToString(_cultureInfo)}",
                             $"tyreSurfaceTempRearLeft={carTelemetryData.TyresSurfaceTemperature.RearLeft.ToString(_cultureInfo)}",
                             $"tyreSurfaceTempRearRight={carTelemetryData.TyresSurfaceTemperature.RearRight.ToString(_cultureInfo)}"
                         };

            writeData.Append(' ');
            writeData.AppendJoin(',', fields);

            _writeChannel.Writer.TryWrite(writeData.ToString());

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }
    }

    /// <inheritdoc/>
    public void WriteCarStatus(ICarStatusDataBase carStatusData, ISessionRuntimeData sessionRuntimeData, int currentLapNumber)
    {
        using var currentActivity = AppActivity.SrvSource.StartActivity("TelemetryWriteCarStatus");

        if (IsReady)
        {
            var writeData = new StringBuilder(512);

            writeData.Append(_cultureInfo, $"CarStatus,lapNumber={currentLapNumber.ToString(_cultureInfo)},session={sessionRuntimeData.CurrentSessionId.ToString(_cultureInfo)},type={sessionRuntimeData.CurrentSessionType.ToString()}");

            var fields = new[]
                         {
                             $"ersDeployed={carStatusData.ERSDeployedThisLap.ToString(DefaultFloatFormat, _cultureInfo)}",
                             $"ersHarvestedMGUH={carStatusData.ERSHarvestedThisLapMGUH.ToString(DefaultFloatFormat, _cultureInfo)}",
                             $"ersHarvestedMGUK={carStatusData.ERSHarvestedThisLapMGUK.ToString(DefaultFloatFormat, _cultureInfo)}",
                             $"fuelLevel={carStatusData.FuelInTank.ToString("0.00", _cultureInfo)}",
                             $"fuelRemainingLaps={carStatusData.FuelRemainingLaps.ToString("0.00", _cultureInfo)}",
                             $"tyreCompound=\"{carStatusData.VisualTyreCompound}\""
                         };

            writeData.Append(' ');
            writeData.AppendJoin(',', fields);

            _writeChannel.Writer.TryWrite(writeData.ToString());

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }
    }

    /// <summary>
    /// Writes a collection of telemetry records to an InfluxDB instance asynchronously
    /// </summary>
    /// <param name="records">A list of telemetry records to be written. Each record should be formatted according to InfluxDB's expected input</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests. If the operation is canceled, the method will terminate early</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    private async Task WriteRecordsToInflux(List<string> records, CancellationToken cancellationToken)
    {
        using var currentActivity = AppActivity.SrvSource.StartActivity("TelemetryWriteToInflux", ActivityKind.Producer, null);

        try
        {
            if (IsReady)
            {
                var writeApi = _influxDBClient?.GetWriteApiAsync();

                if (writeApi != null)
                {
                    currentActivity?.SetTag("f1.telemetry_records", records.Count);

                    await writeApi.WriteRecordsAsync(records, WritePrecision.Ms, Configuration.Bucket, Configuration.Organization, cancellationToken).ConfigureAwait(false);

                    currentActivity?.SetStatus(ActivityStatusCode.Ok);
                }
            }
        }
        catch (Exception ex)
        {
            currentActivity?.SetStatus(ActivityStatusCode.Error, "Failed to write telemetry data to InfluxDB");
            currentActivity?.AddException(ex);
        }
    }

    #endregion // ITelemetryWriter

    #region IDisposable

    /// <inheritdoc/>
    public void Dispose()
    {
        // Complete the channel so the write task exits once it is drained
        _writeChannel?.Writer.TryComplete();

        _ctsWrite?.Cancel();
        _ctsWrite?.Dispose();

        _ctsWrite = null;

        _influxDBClient?.Dispose();

        _influxDBClient = null;
    }

    #endregion // IDisposable
}