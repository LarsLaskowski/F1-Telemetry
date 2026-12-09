using System.Runtime.CompilerServices;

using F1Server.Core.Interfaces;
using F1Server.Core.Observability;
using F1Server.Data;
using F1Server.Observability;
using F1Server.Service.Cache;
using F1Server.Service.CarTelemetries;
using F1Server.Service.Championships;
using F1Server.Service.FastestLaps;
using F1Server.Service.FinalClassifications;
using F1Server.Service.Games;
using F1Server.Service.SessionParticipants;
using F1Server.Service.Sessions;
using F1Server.Service.Tracks;
using F1Server.WebApi.Core;
using F1Server.WebApi.Hubs;

using Microsoft.Extensions.Caching.Hybrid;

using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

[assembly: InternalsVisibleToAttribute("F1Server.Tests")]

namespace F1Server.WebApi;

/// <summary>
/// Class providing web hosting with angular
/// </summary>
public class WebHosting : IWebHosting
{
    #region Fields

    private CancellationTokenSource? _cts;
    private WebApplication? _webApplication;

    /// <summary>
    /// Logger used to record diagnostics for the fire-and-forget startup tasks
    /// </summary>
    private ILogger? _logger;

    #endregion // Fields

    #region Static methods

    /// <summary>
    /// Configures the tracer provider of the web host: the HTTP instrumentation only, without the sources of the service
    /// </summary>
    /// <param name="tracing">The tracer provider builder to configure</param>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for tracing</param>
    internal static void ConfigureWebTracing(TracerProviderBuilder tracing, ObservabilityConfiguration observabilityConfiguration, ResourceBuilder resourceBuilder)
    {
        // Skeleton: removed with the implementation
#pragma warning disable RH2003, S1172
        throw new NotImplementedException();
#pragma warning restore RH2003, S1172
    }

    /// <summary>
    /// Configures the meter provider of the web host: the HTTP instrumentation only, without the meter of the service
    /// </summary>
    /// <param name="metrics">The meter provider builder to configure</param>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for metrics</param>
    internal static void ConfigureWebMetrics(MeterProviderBuilder metrics, ObservabilityConfiguration observabilityConfiguration, ResourceBuilder resourceBuilder)
    {
        // Skeleton: removed with the implementation
#pragma warning disable RH2003, S1172
        throw new NotImplementedException();
#pragma warning restore RH2003, S1172
    }

    /// <summary>
    /// Creates the logger for the start-up tasks from the services of the web application
    /// </summary>
    /// <param name="webApplicationServices">The services of the built web application</param>
    /// <returns>The logger of the web host</returns>
    internal static ILogger CreateStartupLogger(IServiceProvider webApplicationServices)
    {
        // Skeleton: removed with the implementation
#pragma warning disable RH2003, S1172
        throw new NotImplementedException();
#pragma warning restore RH2003, S1172
    }

    #endregion // Static methods

    #region Private methods

    /// <summary>
    /// Set observability capabilities
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    /// <param name="builder">Builder object</param>
    private void SetObservability(IServiceProvider serviceProvider, WebApplicationBuilder builder)
    {
        var isDevelopment = builder.Environment.IsDevelopment();
        var instanceName = isDevelopment ? "Development" : "Production";

        var otl = builder.Services.AddOpenTelemetry()
                                  .ConfigureResource(c => c.AddService(ServiceInformation.ServiceName,
                                                                       serviceVersion: ServiceInformation.ServiceVersion,
                                                                       serviceInstanceId: instanceName));

        var observabilityConfiguration = serviceProvider?.GetRequiredService<Observability.ObservabilityConfiguration>();

        if (observabilityConfiguration != null)
        {
            var resourceBuilder = ResourceBuilder.CreateDefault().AddService(ServiceInformation.ServiceName, serviceVersion: ServiceInformation.ServiceVersion, serviceInstanceId: instanceName);

            ActivateTracing(observabilityConfiguration, otl, resourceBuilder);
            ActivateLogging(observabilityConfiguration, builder, resourceBuilder);
            ActivateMetrics(observabilityConfiguration, otl, resourceBuilder);
        }
    }

    /// <summary>
    /// Configures and activates OpenTelemetry tracing for the application
    /// </summary>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="otl">The <see cref="OpenTelemetry.OpenTelemetryBuilder"/> used to configure OpenTelemetry tracing</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for tracing</param>
    private void ActivateTracing(ObservabilityConfiguration observabilityConfiguration, OpenTelemetry.OpenTelemetryBuilder? otl, ResourceBuilder resourceBuilder)
    {
        if (observabilityConfiguration.OpenTelemetryTracesEndpoint is not null)
        {
            otl?.WithTracing(t =>
                             {
                                 t.SetResourceBuilder(resourceBuilder);
                                 t.AddSource("F1-Telemetry-WebAPI");
                                 t.AddSource("F1-Telemetry");
                                 t.SetSampler(new AlwaysOnSampler());
                                 t.AddAspNetCoreInstrumentation(options =>
                                                                {
                                                                    options.Filter = filter =>
                                                                                     {
                                                                                         var framework = false;
                                                                                         var swagger = false;

                                                                                         framework = filter.Request?.Path.Value != null && filter.Request.Path.Value.Contains("_framework", StringComparison.OrdinalIgnoreCase);
                                                                                         swagger = filter.Request?.Path.Value != null && filter.Request.Path.Value.Contains("swagger", StringComparison.OrdinalIgnoreCase);

                                                                                         return framework == false && swagger == false;
                                                                                     };
                                                                });

                                 t.AddHttpClientInstrumentation();

                                 if (observabilityConfiguration.OpenTelemetryTarget == TracingTarget.OpenTelemetry)
                                 {
                                     t.AddOtlpExporter(o =>
                                                       {
                                                           o.Endpoint = observabilityConfiguration.OpenTelemetryTracesEndpoint;
                                                           o.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.Grpc;
                                                       });
                                 }

                                 if (observabilityConfiguration.OpenTelemetryTarget is TracingTarget.Console)
                                 {
                                     t.AddConsoleExporter();
                                 }
                             });
        }
    }

    /// <summary>
    /// Configures logging for the application using OpenTelemetry and other logging providers
    /// </summary>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="builder">The <see cref="WebApplicationBuilder"/> used to configure the application's logging services</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for logging</param>
    private void ActivateLogging(ObservabilityConfiguration observabilityConfiguration, WebApplicationBuilder builder, ResourceBuilder resourceBuilder)
    {
        if (observabilityConfiguration.OpenTelemetryLoggingEndpoint is not null)
        {
            builder.Logging.AddOpenTelemetry(options =>
                                             {
                                                 options.SetResourceBuilder(resourceBuilder);

                                                 options.IncludeFormattedMessage = true;
                                                 options.IncludeScopes = true;
                                                 options.ParseStateValues = true;

                                                 options.AddOtlpExporter(options =>
                                                                         {
                                                                             options.Endpoint = observabilityConfiguration.OpenTelemetryLoggingEndpoint;
                                                                             options.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.Grpc;
                                                                         });
                                             });

            builder.Logging.SetMinimumLevel(LogLevel.Information);
        }
    }

    /// <summary>
    /// Configures and activates OpenTelemetry metrics for the application
    /// </summary>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="otl">An optional <see cref="OpenTelemetry.OpenTelemetryBuilder"/> used to configure OpenTelemetry metrics</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for metrics</param>
    private void ActivateMetrics(ObservabilityConfiguration observabilityConfiguration, OpenTelemetryBuilder? otl, ResourceBuilder resourceBuilder)
    {
        if (observabilityConfiguration.OpenTelemetryMetricsEndpoint is not null)
        {
            otl?.WithMetrics(m =>
                             {
                                 m.SetResourceBuilder(resourceBuilder);
                                 m.AddAspNetCoreInstrumentation();
                                 m.AddHttpClientInstrumentation();
                                 m.AddMeter(MetricsName.F1MeterName);
                                 m.AddMeter("Microsoft.AspNetCore.Diagnostics");
                                 m.AddMeter("Microsoft.AspNetCore.Routing");
                                 m.AddMeter("Microsoft.AspNetCore.Server.Kestrel");
                                 m.AddOtlpExporter(o =>
                                                   {
                                                       o.Endpoint = observabilityConfiguration.OpenTelemetryMetricsEndpoint;
                                                       o.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.Grpc;
                                                   });
                             });
        }
    }

    /// <summary>
    /// Initializes the fastest lap per session cache asynchronously
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests. If the operation is canceled, the task will be terminated</param>
    /// <returns>A task representing the asynchronous operation</returns>
    private async Task StartupCache(CancellationToken cancellationToken)
    {
        await FastestLapPerSessionCache.InitializeCacheAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Observes a fire-and-forget startup task so that a faulting task is logged instead of staying unobserved
    /// </summary>
    /// <param name="task">The fire-and-forget task to observe</param>
    /// <param name="errorMessage">The message logged when the task faults</param>
    /// <param name="onFault">An optional action invoked when the task faults</param>
    private void ObserveStartupTask(Task task, string errorMessage, Action? onFault = null)
    {
        task.ContinueWith(completedTask =>
                          {
                              var exception = completedTask.Exception?.GetBaseException();

                              _logger?.LogError(exception, errorMessage);

                              onFault?.Invoke();
                          },
                          CancellationToken.None,
                          TaskContinuationOptions.OnlyOnFaulted,
                          TaskScheduler.Default);
    }

    #endregion // Private methods

    #region IWebHosting

    /// <inheritdoc/>
    public bool IsRunning { get; private set; }

    /// <inheritdoc/>
    public void StartWebHosting(IServiceProvider serviceProvider)
    {
        if (IsRunning == false)
        {
            var builder = WebApplication.CreateBuilder();

            var applicationData = serviceProvider.GetRequiredService<F1ServerApplicationData>();

            builder.Services.AddSingleton<F1ServerApplicationData>(applicationData);
            builder.Services.AddSingleton<TimerManager>();
            builder.Services.AddHostedService<LivePositionsBroadcaster>();

            // Business logic used by the controllers, so the controllers stay limited to the transport concerns
            builder.Services.AddScoped<ChampionshipService>();
            builder.Services.AddScoped<CarTelemetryService>();
            builder.Services.AddScoped<FastestLapService>();
            builder.Services.AddScoped<FinalClassificationService>();
            builder.Services.AddScoped<GameService>();
            builder.Services.AddScoped<ParticipantService>();
            builder.Services.AddScoped<SessionService>();
            builder.Services.AddScoped<TrackService>();

            SetObservability(serviceProvider, builder);

            builder.Services.AddSwaggerGen();
            builder.Services.AddSignalR();
            builder.Services.AddHybridCache(options =>
                                            {
                                                options.DefaultEntryOptions = new HybridCacheEntryOptions
                                                                              {
                                                                                  Expiration = TimeSpan.FromMinutes(5),
                                                                                  LocalCacheExpiration = TimeSpan.FromMinutes(5)
                                                                              };
                                            });

            builder.Services.AddCors(options => options.AddPolicy("F1ServerAllowSpecification",
                                                                  build => build.AllowAnyMethod()
                                                                                .AllowAnyHeader()
                                                                                .AllowAnyOrigin()));

            builder.Services.AddControllersWithViews().AddApplicationPart(typeof(WebHosting).Assembly);
            builder.Services.AddEndpointsApiExplorer();

            _webApplication = builder.Build();

            _logger = applicationData.Logger ?? _webApplication.Services.GetRequiredService<ILoggerFactory>().CreateLogger<WebHosting>();

            if (_webApplication.Environment.IsDevelopment() == false)
            {
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                _webApplication.UseHsts();

                _webApplication.UseHttpsRedirection();
            }
            else
            {
                _webApplication.UseSwagger();

                _webApplication.UseSwaggerUI(options =>
                                             {
                                                 options.SwaggerEndpoint("/swagger/v1/swagger.json", "v1");
                                                 options.RoutePrefix = "swagger";
                                             });

                _webApplication.UseDeveloperExceptionPage();

                _webApplication.Urls.Add("http://+:4812");
            }

            _webApplication.UseStaticFiles();
            _webApplication.UseDefaultFiles();
            _webApplication.UseRouting();
            _webApplication.UseStatusCodePages();

            _webApplication.UseCors("F1ServerAllowSpecification");

            _webApplication.UseResponseCaching();

            _webApplication.MapControllerRoute("default", "{controller}/{action=Index}/{id?}");

            _webApplication.MapHub<LiveSessionHub>("/live");

            _webApplication.MapFallbackToFile("index.html");

            _cts = new CancellationTokenSource();

            ObserveStartupTask(_webApplication.StartAsync(_cts.Token), "Error starting the web application host!", () => IsRunning = false);

            IsRunning = true;

            ObserveStartupTask(StartupCache(_cts.Token), "Error initializing the fastest lap per session cache!");
        }
    }

    /// <inheritdoc/>
    public bool StopWebHosting()
    {
        if (IsRunning)
        {
            _webApplication?.StopAsync(_cts?.Token ?? CancellationToken.None).GetAwaiter().GetResult();

            _cts?.Cancel();
            _cts?.Dispose();

            _cts = null;

            IsRunning = false;
        }

        return IsRunning;
    }

    #endregion // IWebHosting

    #region IDisposable

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Internal dispose method
    /// </summary>
    /// <param name="disposing">Dispose flag</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Dispose();

            _webApplication?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    #endregion // IDisposable
}