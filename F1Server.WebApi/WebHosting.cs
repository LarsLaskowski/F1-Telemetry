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

using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Mvc;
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

    #region Constants

    /// <summary>
    /// Name of the CORS policy
    /// </summary>
    internal const string CorsPolicyName = "F1ServerAllowSpecification";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Registers the cross-origin rules
    /// </summary>
    /// <param name="services">Service collection</param>
    /// <param name="allowedOrigins">Origins that may call the service from another origin</param>
    internal static void AddCrossOriginRules(IServiceCollection services, IReadOnlyList<string> allowedOrigins)
    {
        var policy = new CorsPolicyBuilder().WithOrigins([.. allowedOrigins])
                                            .AllowAnyMethod()
                                            .AllowAnyHeader()
                                            .Build();

        services.AddCors(options => options.AddPolicy(CorsPolicyName, policy));
        services.AddSingleton(policy);
        services.Configure<MvcOptions>(options => options.Filters.Add(new CrossOriginPostFilter(policy)));
    }

    /// <summary>
    /// Adds the cross-origin rules to the request pipeline, after the routing that selects the endpoint
    /// </summary>
    /// <param name="app">Application builder</param>
    internal static void UseCrossOriginRules(IApplicationBuilder app)
    {
        app.UseCors(CorsPolicyName);
        app.UseMiddleware<CrossOriginHubMiddleware>();
    }

    /// <summary>
    /// Registers the rules that decide which requests are answered: the cross-origin rules and the accepted host names
    /// </summary>
    /// <param name="builder">Builder of the web application</param>
    /// <param name="serviceProvider">Services that provide the settings</param>
    internal static void AddRequestRules(WebApplicationBuilder builder, IServiceProvider serviceProvider)
    {
        AddCrossOriginRules(builder.Services, serviceProvider.GetRequiredService<CrossOriginSettings>().GetAllowedOrigins(builder.Environment.IsDevelopment()));

        var allowedHosts = serviceProvider.GetRequiredService<AllowedHostSettings>().AllowedHosts;

        // An empty list stays unset, so that the framework's own AllowedHosts setting keeps working
        if (allowedHosts.Count > 0)
        {
            // The host filter of the framework runs in front of the whole pipeline
            builder.Services.Configure<HostFilteringOptions>(options => options.AllowedHosts = [.. allowedHosts]);
        }
    }

    /// <summary>
    /// Configures the tracer provider of the web host: the HTTP instrumentation only, without the sources of the service
    /// </summary>
    /// <param name="tracing">The tracer provider builder to configure</param>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for tracing</param>
    internal static void ConfigureWebTracing(TracerProviderBuilder tracing, ObservabilityConfiguration observabilityConfiguration, ResourceBuilder resourceBuilder)
    {
        tracing.SetResourceBuilder(resourceBuilder);
        tracing.SetSampler(new AlwaysOnSampler());
        tracing.AddAspNetCoreInstrumentation(options =>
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

        tracing.AddHttpClientInstrumentation();

        if (observabilityConfiguration.OpenTelemetryTarget == TracingTarget.OpenTelemetry
            && observabilityConfiguration.OpenTelemetryTracesEndpoint is { } tracesEndpoint)
        {
            tracing.AddOtlpExporter(o =>
                                    {
                                        o.Endpoint = tracesEndpoint;
                                        o.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.Grpc;
                                    });
        }

        if (observabilityConfiguration.OpenTelemetryTarget is TracingTarget.Console)
        {
            tracing.AddConsoleExporter();
        }
    }

    /// <summary>
    /// Configures the meter provider of the web host: the HTTP instrumentation only, without the meter of the service
    /// </summary>
    /// <param name="metrics">The meter provider builder to configure</param>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for metrics</param>
    internal static void ConfigureWebMetrics(MeterProviderBuilder metrics, ObservabilityConfiguration observabilityConfiguration, ResourceBuilder resourceBuilder)
    {
        metrics.SetResourceBuilder(resourceBuilder);
        metrics.AddAspNetCoreInstrumentation();
        metrics.AddHttpClientInstrumentation();
        metrics.AddMeter("Microsoft.AspNetCore.Diagnostics");
        metrics.AddMeter("Microsoft.AspNetCore.Routing");
        metrics.AddMeter("Microsoft.AspNetCore.Server.Kestrel");

        if (observabilityConfiguration.OpenTelemetryMetricsEndpoint is { } metricsEndpoint)
        {
            metrics.AddOtlpExporter(o =>
                                    {
                                        o.Endpoint = metricsEndpoint;
                                        o.Protocol = OpenTelemetry.Exporter.OtlpExportProtocol.Grpc;
                                    });
        }
    }

    /// <summary>
    /// Creates the logger for the start-up tasks from the services of the web application
    /// </summary>
    /// <param name="webApplicationServices">The services of the built web application</param>
    /// <returns>The logger of the web host</returns>
    internal static ILogger CreateStartupLogger(IServiceProvider webApplicationServices)
    {
        return webApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger<WebHosting>();
    }

    /// <summary>
    /// Configures and activates OpenTelemetry tracing for the application
    /// </summary>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="otl">The <see cref="OpenTelemetry.OpenTelemetryBuilder"/> used to configure OpenTelemetry tracing</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for tracing</param>
    private static void ActivateTracing(ObservabilityConfiguration observabilityConfiguration, OpenTelemetry.OpenTelemetryBuilder? otl, ResourceBuilder resourceBuilder)
    {
        if (observabilityConfiguration.OpenTelemetryTracesEndpoint is not null)
        {
            otl?.WithTracing(t => ConfigureWebTracing(t, observabilityConfiguration, resourceBuilder));
        }
    }

    /// <summary>
    /// Configures logging for the application using OpenTelemetry and other logging providers
    /// </summary>
    /// <param name="observabilityConfiguration">The configuration object containing observability settings</param>
    /// <param name="builder">The <see cref="WebApplicationBuilder"/> used to configure the application's logging services</param>
    /// <param name="resourceBuilder">The <see cref="ResourceBuilder"/> used to define the resource attributes for logging</param>
    private static void ActivateLogging(ObservabilityConfiguration observabilityConfiguration, WebApplicationBuilder builder, ResourceBuilder resourceBuilder)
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
    private static void ActivateMetrics(ObservabilityConfiguration observabilityConfiguration, OpenTelemetryBuilder? otl, ResourceBuilder resourceBuilder)
    {
        if (observabilityConfiguration.OpenTelemetryMetricsEndpoint is not null)
        {
            otl?.WithMetrics(m => ConfigureWebMetrics(m, observabilityConfiguration, resourceBuilder));
        }
    }

    /// <summary>
    /// Initializes the fastest lap per session cache asynchronously
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests. If the operation is canceled, the task will be terminated</param>
    /// <returns>A task representing the asynchronous operation</returns>
    private static async Task StartupCache(CancellationToken cancellationToken)
    {
        await FastestLapPerSessionCache.InitializeCacheAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Registers the business logic used by the controllers, so the controllers stay limited to the transport concerns
    /// </summary>
    /// <param name="services">The service collection of the web application builder</param>
    private static void AddBusinessServices(IServiceCollection services)
    {
        services.AddScoped<ChampionshipService>();
        services.AddScoped<CarTelemetryService>();
        services.AddScoped<FastestLapService>();
        services.AddScoped<FinalClassificationService>();
        services.AddScoped<GameService>();
        services.AddScoped<ParticipantService>();
        services.AddScoped<SessionService>();
        services.AddScoped<TrackService>();
    }

    /// <summary>
    /// Set observability capabilities
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    /// <param name="builder">Builder object</param>
    private static void SetObservability(IServiceProvider serviceProvider, WebApplicationBuilder builder)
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

    #endregion // Static methods

    #region Private methods

    /// <summary>
    /// Observes a fire-and-forget startup task so that a faulting task is logged instead of staying unobserved
    /// </summary>
    /// <param name="task">The fire-and-forget task to observe</param>
    /// <param name="logFault">The logger message invoked with the exception when the task faults</param>
    /// <param name="onFault">An optional action invoked when the task faults</param>
    private void ObserveStartupTask(Task task, Action<ILogger, Exception?> logFault, Action? onFault = null)
    {
        task.ContinueWith(completedTask =>
                          {
                              var exception = completedTask.Exception?.GetBaseException();

                              if (_logger is not null)
                              {
                                  logFault(_logger, exception);
                              }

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
            builder.Services.AddSingleton<LivePositionsSubscribers>();
            builder.Services.AddHostedService<LivePositionsBroadcaster>();

            AddBusinessServices(builder.Services);

            SetObservability(serviceProvider, builder);

            builder.Services.AddSwaggerGen();
            builder.Services.AddSignalR();
            builder.Services.AddHybridCache(options =>
                                            {
                                                // A larger value is not cached and logged as error on every request; one entry, the session list, is bounded by it
                                                options.MaximumPayloadBytes = 16 * 1024 * 1024;
                                                options.DefaultEntryOptions = new HybridCacheEntryOptions
                                                                              {
                                                                                  Expiration = TimeSpan.FromMinutes(5),
                                                                                  LocalCacheExpiration = TimeSpan.FromMinutes(5)
                                                                              };
                                            });

            AddRequestRules(builder, serviceProvider);

            builder.Services.AddControllersWithViews().AddApplicationPart(typeof(WebHosting).Assembly);
            builder.Services.AddEndpointsApiExplorer();

            _webApplication = builder.Build();

            _logger = CreateStartupLogger(_webApplication.Services);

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

            UseCrossOriginRules(_webApplication);

            _webApplication.UseResponseCaching();

            _webApplication.MapControllerRoute("default", "{controller}/{action=Index}/{id?}");

            _webApplication.MapHub<LiveSessionHub>("/live");

            _webApplication.MapFallbackToFile("index.html");

            _cts = new CancellationTokenSource();

            ObserveStartupTask(_webApplication.StartAsync(_cts.Token), WebHostingLog.WebApplicationStartFailed, () => IsRunning = false);

            IsRunning = true;

            ObserveStartupTask(StartupCache(_cts.Token), WebHostingLog.FastestLapCacheInitializationFailed);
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