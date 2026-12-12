using System.Net;
using FrameHub.Companion.Pairing;
using FrameHub.Companion.Persistence;
using FrameHub.Companion.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace FrameHub.Companion.Authentication;

public sealed class CompanionAuthMiddleware
{
    private const string PairingRequestPath = "/api/v1/pairing/request";
    private const string HardwareMonitorPath = "/api/v1/telemetry/hardware-monitor";

    // The first matching rule wins, so the CPU rules precede the session-optimization tree
    // that also covers their paths. A request matching no rule requires a paired device.
    private static readonly EndpointRule[] EndpointRules =
    [
        new() { Path = "/api/v1/status", Scope = CompanionScopes.ReadStatus, AnonymousOnLoopback = true },

        Read("/api/v1/telemetry", CompanionScopes.ReadTelemetry),
        Read(HardwareMonitorPath, CompanionScopes.ReadTelemetry),
        Write(HardwareMonitorPath, CompanionScopes.WriteTelemetry),
        Write("/api/v1/telemetry/ws-ticket", CompanionScopes.ReadTelemetry),

        Read("/api/v1/benchmarks", CompanionScopes.ReadBenchmarks) with { IncludesSubpaths = true },
        Write("/api/v1/benchmarks", CompanionScopes.WriteBenchmarks) with { IncludesSubpaths = true },

        Read("/api/v1/library", CompanionScopes.ReadLibrary) with { IncludesSubpaths = true },
        Write("/api/v1/library", CompanionScopes.WriteLaunch) with { IncludesSubpaths = true },

        Read("/api/v1/background-apps", CompanionScopes.ReadBackgroundApps) with { IncludesSubpaths = true },
        Write("/api/v1/background-apps", CompanionScopes.WriteBackgroundApps) with { IncludesSubpaths = true },

        Read("/api/v1/session-optimization/cpu", CompanionScopes.ReadOptimizationCpu) with { IncludesSubpaths = true },
        Write("/api/v1/session-optimization/cpu", CompanionScopes.WriteOptimizationCpu) with { IncludesSubpaths = true },

        Read("/api/v1/session-optimization", CompanionScopes.ReadOptimization) with { IncludesSubpaths = true },
        Write("/api/v1/session-optimization", CompanionScopes.WriteOptimization) with { IncludesSubpaths = true }
    ];

    private readonly RequestDelegate _next;

    public CompanionAuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(
        HttpContext context,
        DeviceRecordStore deviceStore,
        PairingEngine pairingEngine,
        CompanionOptions options,
        PairingRateLimiter rateLimiter)
    {
        if (!IsHostAllowed(context.Request.Host.Value ?? string.Empty, options))
        {
            return RejectAsync(context, StatusCodes.Status400BadRequest, "Invalid Host header.");
        }

        string path = context.Request.Path.Value?.TrimEnd('/') ?? string.Empty;
        if (path.Equals(PairingRequestPath, StringComparison.OrdinalIgnoreCase))
        {
            return HandlePairingRequestAsync(context, pairingEngine, rateLimiter);
        }

        EndpointRule? rule = Array.Find(EndpointRules, candidate => candidate.Matches(path, context.Request.Method));
        if (rule is { AnonymousOnLoopback: true } && IsLoopbackConnection(context.Connection))
        {
            return _next(context);
        }

        return AuthorizeAsync(context, deviceStore, rule?.Scope);
    }

    private Task HandlePairingRequestAsync(HttpContext context, PairingEngine pairingEngine, PairingRateLimiter rateLimiter)
    {
        if (!pairingEngine.GetCurrentStatus().IsActive)
        {
            return RejectAsync(context, StatusCodes.Status400BadRequest, "Pairing window is not active.");
        }

        string clientIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (rateLimiter.IsRateLimited(clientIp))
        {
            return RejectAsync(context, StatusCodes.Status429TooManyRequests, "Too many pairing attempts.");
        }

        return _next(context);
    }

    /// <summary>
    /// Lets a paired device through when it holds <paramref name="requiredScope"/>;
    /// a null scope accepts any paired device.
    /// </summary>
    private Task AuthorizeAsync(HttpContext context, DeviceRecordStore deviceStore, string? requiredScope)
    {
        PairedDeviceRecord? device = FindBearerDevice(context.Request, deviceStore);
        if (device == null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        if (requiredScope != null && !device.Scopes.Contains(requiredScope, StringComparer.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        deviceStore.UpdateLastUsed(device.Id, DateTimeOffset.UtcNow);
        context.Items["PairedDevice"] = device;
        return _next(context);
    }

    private static PairedDeviceRecord? FindBearerDevice(HttpRequest request, DeviceRecordStore deviceStore)
    {
        string authHeader = request.Headers["Authorization"].FirstOrDefault() ?? string.Empty;
        if (!authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string token = authHeader.Substring("Bearer ".Length).Trim();
        if (string.IsNullOrWhiteSpace(token) || deviceStore.IsFaulted)
        {
            return null;
        }

        return deviceStore.FindByCredentialHash(PairingEngine.HashCredential(token));
    }

    internal static bool IsHostAllowed(string hostHeader, CompanionOptions options)
    {
        if (string.IsNullOrWhiteSpace(hostHeader)) return false;

        string hostWithoutPort = hostHeader;
        int colonIdx = hostHeader.IndexOf(':');
        if (colonIdx >= 0)
        {
            hostWithoutPort = hostHeader.Substring(0, colonIdx);
        }

        // Always allow 127.0.0.1 and localhost
        if (hostWithoutPort.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
            hostWithoutPort.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // If LAN enabled and selected LAN IPv4 set, allow exact LAN IPv4
        if (options.LanEnabled && !string.IsNullOrWhiteSpace(options.LanAddress))
        {
            if (hostWithoutPort.Equals(options.LanAddress.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsLoopbackConnection(ConnectionInfo connection) =>
        IsLoopback(connection.LocalIpAddress) && IsLoopback(connection.RemoteIpAddress);

    private static bool IsLoopback(IPAddress? address) => address != null && IPAddress.IsLoopback(address);

    private static Task RejectAsync(HttpContext context, int statusCode, string message)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsync(message);
    }

    /// <summary>A read is open to loopback callers; LAN callers need the scope.</summary>
    private static EndpointRule Read(string path, string scope) =>
        new() { Path = path, Scope = scope, Method = HttpMethods.Get, AnonymousOnLoopback = true };

    /// <summary>A write needs the scope from every caller, loopback included.</summary>
    private static EndpointRule Write(string path, string scope) =>
        new() { Path = path, Scope = scope, Method = HttpMethods.Post };

    private sealed record EndpointRule
    {
        public required string Path { get; init; }

        public required string Scope { get; init; }

        /// <summary>Null matches every method.</summary>
        public string? Method { get; init; }

        public bool IncludesSubpaths { get; init; }

        public bool AnonymousOnLoopback { get; init; }

        public bool Matches(string path, string method) => MatchesMethod(method) && MatchesPath(path);

        private bool MatchesMethod(string method) => Method == null || HttpMethods.Equals(method, Method);

        private bool MatchesPath(string path) =>
            path.Equals(Path, StringComparison.OrdinalIgnoreCase)
            || (IncludesSubpaths && path.StartsWith(Path + "/", StringComparison.OrdinalIgnoreCase));
    }
}
