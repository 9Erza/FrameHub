using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using FrameHub.Companion.Authentication;
using FrameHub.Companion.Handlers;
using FrameHub.Companion.Network;
using FrameHub.Companion.Pairing;
using FrameHub.Companion.Persistence;
using FrameHub.Companion.Providers;
using FrameHub.Companion.RateLimiting;
using FrameHub.Core.Logging;
using FrameHub.Core.Services;

namespace FrameHub.Companion;

public sealed class CompanionServer : IAsyncDisposable, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _statusLock = new();
    private WebApplication? _app;
    private CompanionStatusInfo _status = new();
    private bool _disposed;
    private ITelemetrySnapshotProvider? _snapshotProvider;
    private ICompanionBenchmarkProvider? _benchmarkProvider;
    private ICompanionPresentationPreferencesProvider? _preferencesProvider;
    private ICompanionLibraryProvider? _libraryProvider;
    private ICompanionBackgroundAppsProvider? _backgroundAppsProvider;
    private ICompanionSessionOptimizationProvider? _sessionOptimizationProvider;
    private ICompanionHardwareMonitoringProvider? _hardwareMonitoringProvider;
    private Func<IHardwareMonitorLease>? _hardwareLeaser;

    public DeviceRecordStore DeviceStore { get; }
    public PairingEngine PairingEngine { get; }
    public PairingRateLimiter RateLimiter { get; }
    public WebSocketTicketStore TicketStore { get; }

    public CompanionStatusInfo Status
    {
        get
        {
            lock (_statusLock)
            {
                return _status;
            }
        }
        private set
        {
            lock (_statusLock)
            {
                _status = value;
            }

            var handlers = StatusChanged;
            if (handlers == null) return;
            foreach (EventHandler<CompanionStatusInfo> handler in handlers.GetInvocationList())
            {
                try { handler(this, value); }
                catch (Exception ex) { LoggerService.Instance.Warn($"Companion status subscriber failed: {ex.Message}"); }
            }
        }
    }

    public event EventHandler<CompanionStatusInfo>? StatusChanged;

    public CompanionServer(DeviceRecordStore? deviceStore = null, Func<DateTimeOffset>? clock = null)
    {
        DeviceStore = deviceStore ?? new DeviceRecordStore();
        PairingEngine = new PairingEngine(DeviceStore, clock);
        RateLimiter = new PairingRateLimiter(5, TimeSpan.FromMinutes(1), clock);
        TicketStore = new WebSocketTicketStore(clock);
    }

    public void ConfigureTelemetryProvider(ITelemetrySnapshotProvider provider, Func<IHardwareMonitorLease>? hardwareLeaser = null)
    {
        _snapshotProvider = provider;
        _hardwareLeaser = hardwareLeaser;
    }

    public void ConfigureHardwareMonitoringProvider(ICompanionHardwareMonitoringProvider provider)
    {
        _hardwareMonitoringProvider = provider;
    }

    public void ConfigureBenchmarkProvider(ICompanionBenchmarkProvider provider)
    {
        _benchmarkProvider = provider;
    }

    public void ConfigurePresentationPreferencesProvider(ICompanionPresentationPreferencesProvider provider)
    {
        _preferencesProvider = provider;
    }

    public void ConfigureLibraryProvider(ICompanionLibraryProvider provider)
    {
        _libraryProvider = provider;
    }

    public void ConfigureBackgroundAppsProvider(ICompanionBackgroundAppsProvider provider)
    {
        _backgroundAppsProvider = provider;
    }

    public void ConfigureSessionOptimizationProvider(ICompanionSessionOptimizationProvider provider)
    {
        _sessionOptimizationProvider = provider;
    }

    public async Task<bool> StartAsync(CompanionOptions options, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!options.Enabled)
            {
                await StopInternalAsync().ConfigureAwait(false);
                return false;
            }

            if (IsRunningConfigEquivalent(options))
            {
                return true;
            }

            await StopInternalAsync().ConfigureAwait(false);

            Status = new CompanionStatusInfo
            {
                State = CompanionServiceState.Starting,
                Port = options.Port,
                LanEnabled = options.LanEnabled
            };

            WebApplication? app = null;
            (IPAddress? lanIpAddress, string? lanError) = ResolveLanBinding(options);
            bool lanValid = lanIpAddress != null;

            try
            {
                app = BuildApplication(options, lanIpAddress);

                await app.StartAsync(cancellationToken).ConfigureAwait(false);

                _app = app;

                string localUrl = $"http://127.0.0.1:{options.Port}";
                string? lanUrl = lanIpAddress != null ? $"http://{lanIpAddress}:{options.Port}" : null;

                Status = new CompanionStatusInfo
                {
                    State = CompanionServiceState.Running,
                    BoundAddress = localUrl,
                    LanBoundAddress = lanUrl,
                    LanEnabled = options.LanEnabled,
                    LanFaulted = options.LanEnabled && !lanValid,
                    LanErrorMessage = lanError,
                    Port = options.Port,
                    LastErrorMessage = null
                };

                LoggerService.Instance.Info($"FrameHub Companion server started on {localUrl}" + (lanUrl != null ? $" and LAN {lanUrl}" : ""));
                return true;
            }
            catch (Exception ex)
            {
                LoggerService.Instance.Warn($"Failed to start FrameHub Companion on port {options.Port}: {ex.Message}");

                if (app != null)
                {
                    try { await app.StopAsync().ConfigureAwait(false); } catch { }
                    try { await app.DisposeAsync().ConfigureAwait(false); } catch { }
                }

                _app = null;

                Status = new CompanionStatusInfo
                {
                    State = CompanionServiceState.Failed,
                    BoundAddress = null,
                    LanBoundAddress = null,
                    LanEnabled = options.LanEnabled,
                    LanFaulted = options.LanEnabled,
                    LanErrorMessage = ex.Message,
                    Port = options.Port,
                    LastErrorMessage = ex.Message
                };

                return false;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The single LAN IPv4 address to bind, or why LAN access stays off.</summary>
    private static (IPAddress? Address, string? Error) ResolveLanBinding(CompanionOptions options)
    {
        if (!options.LanEnabled) return (null, null);

        if (string.IsNullOrWhiteSpace(options.LanAddress) || !LanAddressService.IsValidLanAddress(options.LanAddress))
        {
            LoggerService.Instance.Warn($"LAN Companion binding rejected: address '{options.LanAddress}' is invalid or unavailable.");
            return (null, "Selected LAN IPv4 address is invalid or unavailable on active network interfaces.");
        }

        return IPAddress.TryParse(options.LanAddress.Trim(), out var parsed) ? (parsed, null) : (null, null);
    }

    private WebApplication BuildApplication(CompanionOptions options, IPAddress? lanIpAddress)
    {
        var builder = CreateIsolatedBuilder();
        var snapshotProvider = _snapshotProvider ?? new NullTelemetrySnapshotProvider();
        RegisterServices(builder.Services, options, snapshotProvider);
        ConfigureListeners(builder.WebHost, options.Port, lanIpAddress);

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(CompanionServer).Assembly);

        var app = builder.Build();
        ConfigurePipeline(app, options, snapshotProvider);
        return app;
    }

    private static WebApplicationBuilder CreateIsolatedBuilder()
    {
        string baseDir = AppContext.BaseDirectory;
        string webRootPath = Path.Combine(baseDir, "wwwroot");

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            ContentRootPath = baseDir,
            WebRootPath = Directory.Exists(webRootPath) ? webRootPath : baseDir,
            EnvironmentName = Environments.Production
        });

        // The host is shaped only by the options passed here. ASP.NET variables a developer
        // set for other projects could otherwise add listeners or return exception details.
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        return builder;
    }

    private void RegisterServices(IServiceCollection services, CompanionOptions options, ITelemetrySnapshotProvider snapshotProvider)
    {
        services.AddSingleton(options);
        services.AddSingleton(DeviceStore);
        services.AddSingleton(PairingEngine);
        services.AddSingleton(RateLimiter);
        services.AddSingleton(TicketStore);
        services.AddSingleton(snapshotProvider);

        if (_benchmarkProvider != null)
        {
            services.AddSingleton(_benchmarkProvider);
        }

        services.AddSingleton<ICompanionPresentationPreferencesProvider>(
            _preferencesProvider ?? new NullCompanionPresentationPreferencesProvider());
        services.AddSingleton<ICompanionLibraryProvider>(
            _libraryProvider ?? new NullCompanionLibraryProvider());
        services.AddSingleton<ICompanionBackgroundAppsProvider>(
            _backgroundAppsProvider ?? new NullCompanionBackgroundAppsProvider());
        services.AddSingleton<ICompanionSessionOptimizationProvider>(
            _sessionOptimizationProvider ?? new NullCompanionSessionOptimizationProvider());
        services.AddSingleton<ICompanionHardwareMonitoringProvider>(
            _hardwareMonitoringProvider ?? new NullCompanionHardwareMonitoringProvider());
    }

    private static void ConfigureListeners(IWebHostBuilder webHost, int port, IPAddress? lanIpAddress)
    {
        webHost.UseKestrel(kestrel =>
        {
            // Strict localhost loopback binding (127.0.0.1) - NEVER 0.0.0.0 or ListenAnyIP
            kestrel.Listen(IPAddress.Parse("127.0.0.1"), port);

            if (lanIpAddress != null)
            {
                // Explicit single LAN IPv4 binding ONLY
                kestrel.Listen(lanIpAddress, port);
            }
        });
    }

    private void ConfigurePipeline(WebApplication app, CompanionOptions options, ITelemetrySnapshotProvider snapshotProvider)
    {
        app.UseWebSockets();

        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.Equals("/api/v1/telemetry/ws", StringComparison.OrdinalIgnoreCase))
            {
                await next();
                return;
            }

            if (!CompanionAuthMiddleware.IsHostAllowed(context.Request.Host.Value ?? string.Empty, options))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("Invalid Host header.");
                return;
            }

            await TelemetryWebSocketHandler.HandleWebSocketRequestAsync(
                context,
                TicketStore,
                DeviceStore,
                snapshotProvider,
                _hardwareLeaser);
        });

        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                ctx.Context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
                ctx.Context.Response.Headers["Pragma"] = "no-cache";
                ctx.Context.Response.Headers["Expires"] = "0";
            }
        });

        app.UseMiddleware<CompanionAuthMiddleware>();
        app.MapControllers();
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed) return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopInternalAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task StopInternalAsync()
    {
        WebApplication? app = _app;
        _app = null;

        PairingEngine.CancelPairingSession();
        TicketStore.Clear();

        if (app != null)
        {
            try
            {
                using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await app.StopAsync(stopCts.Token).ConfigureAwait(false);
            }
            catch { }
            try { await app.DisposeAsync().ConfigureAwait(false); } catch { }
        }

        Status = new CompanionStatusInfo
        {
            State = CompanionServiceState.Stopped,
            BoundAddress = null,
            LanBoundAddress = null,
            LanEnabled = _status.LanEnabled,
            LanFaulted = false,
            LanErrorMessage = null,
            LastErrorMessage = null
        };
    }

    private bool IsRunningConfigEquivalent(CompanionOptions options)
    {
        if (_status.State != CompanionServiceState.Running || _app == null)
        {
            return false;
        }

        if (_status.Port != options.Port || _status.LanEnabled != options.LanEnabled)
        {
            return false;
        }

        if (options.LanEnabled)
        {
            if (_status.LanFaulted)
            {
                return false;
            }

            string? expectedLanUrl = !string.IsNullOrWhiteSpace(options.LanAddress)
                ? $"http://{options.LanAddress.Trim()}:{options.Port}"
                : null;

            if (!string.Equals(_status.LanBoundAddress, expectedLanUrl, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;

        bool gateAcquired = false;
        try
        {
            gateAcquired = await _gate.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch { }

        try
        {
            if (_disposed) return;
            _disposed = true;
            await StopInternalAsync().ConfigureAwait(false);
        }
        finally
        {
            if (gateAcquired)
            {
                _gate.Release();
                _gate.Dispose();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;

        try
        {
            Task.Run(async () => await DisposeAsync().ConfigureAwait(false)).Wait(TimeSpan.FromSeconds(3));
        }
        catch { }
    }
}
