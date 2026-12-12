using System.IO;
using System.Net;
using System.Text;
using FrameHub.Companion.Authentication;
using FrameHub.Companion.Pairing;
using FrameHub.Companion.Persistence;
using FrameHub.Companion.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Companion.Tests;

/// <summary>
/// Pins the authorization policy of <see cref="CompanionAuthMiddleware"/> route by route.
/// Requests are synthetic, so LAN callers are simulated without binding any socket.
/// </summary>
[TestClass]
public sealed class CompanionAuthMiddlewareTests
{
    private const int Port = 47821;

    // Columns: loopback access, method, path, required scope. The scopes are literals on purpose:
    // they are stored in paired-device records, so renaming one must fail here.
    private const string ScopedRouteTable = """
        anonymous GET    /api/v1/status                             read:status
        anonymous POST   /api/v1/status                             read:status
        anonymous DELETE /api/v1/status                             read:status
        anonymous GET    /api/v1/telemetry                          read:telemetry
        anonymous GET    /api/v1/telemetry/hardware-monitor         read:telemetry
        token     POST   /api/v1/telemetry/hardware-monitor         write:telemetry
        token     POST   /api/v1/telemetry/ws-ticket                read:telemetry
        anonymous GET    /api/v1/benchmarks                         read:benchmarks
        anonymous GET    /api/v1/benchmarks/history/compare         read:benchmarks
        token     POST   /api/v1/benchmarks                         write:benchmarks
        token     POST   /api/v1/benchmarks/start                   write:benchmarks
        anonymous GET    /api/v1/library                            read:library
        anonymous GET    /api/v1/library/test-1/icon                read:library
        token     POST   /api/v1/library                            write:launch
        token     POST   /api/v1/library/test-1/launch              write:launch
        anonymous GET    /api/v1/background-apps                    read:background-apps
        anonymous GET    /api/v1/background-apps/test-1             read:background-apps
        token     POST   /api/v1/background-apps                    write:background-apps
        token     POST   /api/v1/background-apps/test-1/start       write:background-apps
        anonymous GET    /api/v1/session-optimization/cpu           read:optimization-cpu
        anonymous GET    /api/v1/session-optimization/cpu/reset     read:optimization-cpu
        token     POST   /api/v1/session-optimization/cpu           write:optimization-cpu
        token     POST   /api/v1/session-optimization/cpu/reset     write:optimization-cpu
        anonymous GET    /api/v1/session-optimization               read:optimization
        anonymous GET    /api/v1/session-optimization/cpuevil       read:optimization
        token     POST   /api/v1/session-optimization               write:optimization
        token     POST   /api/v1/session-optimization/apply         write:optimization
        token     POST   /api/v1/session-optimization/restore       write:optimization
        token     POST   /api/v1/session-optimization/cpuevil       write:optimization
        anonymous get    /API/V1/Status/                            read:status
        token     post   /API/V1/Library/test-1/LAUNCH/             write:launch
        token     POST   /api/v1/session-optimization/CPU/          write:optimization-cpu
        """;

    // Requests that match no rule: any paired device passes, nobody else does.
    private const string UnmatchedRouteTable = """
        GET     /
        GET     /api/v1/unknown
        GET     /api/v1/libraryevil
        GET     /api/v1/benchmarksevil
        GET     /api/v1/background-appsevil
        GET     /api/v1/session-optimizationevil
        GET     /api/v1/telemetryevil
        GET     /api/v1/status/extra
        GET     /api/v1/telemetry/unknown
        GET     /api/v1/telemetry/ws-ticket
        POST    /api/v1/telemetry
        POST    /api/v1/telemetry/hardware-monitor/extra
        POST    /api/v1/pairing/request/extra
        HEAD    /api/v1/benchmarks
        PUT     /api/v1/benchmarks/start
        DELETE  /api/v1/library/test-1
        PATCH   /api/v1/background-apps/test-1
        PUT     /api/v1/session-optimization/cpu
        DELETE  /api/v1/session-optimization
        OPTIONS /api/v1/telemetry/hardware-monitor
        """;

    private string _tempDirectory = null!;
    private DeviceRecordStore _deviceStore = null!;
    private PairingEngine _pairingEngine = null!;
    private RequestDelegate _pipeline = null!;
    private DateTimeOffset _now;
    private bool _reachedEndpoint;

    public static IEnumerable<object[]> ScopedRoutes =>
        Rows(ScopedRouteTable).Select(columns => new object[]
        {
            new ScopedRoute
            {
                AnonymousOnLoopback = columns[0] == "anonymous",
                Call = new Endpoint { Method = columns[1], Path = columns[2] },
                Scope = columns[3]
            }
        });

    public static IEnumerable<object[]> UnmatchedRoutes =>
        Rows(UnmatchedRouteTable).Select(columns => new object[]
        {
            new Endpoint { Method = columns[0], Path = columns[1] }
        });

    public static IEnumerable<object[]> PartlyLoopbackCallers =>
    [
        [Caller.Loopback with { RemoteIp = Caller.Lan.RemoteIp }],
        [Caller.Loopback with { LocalIp = Caller.Lan.LocalIp }],
        [Caller.Loopback with { LocalIp = null }],
        [Caller.Loopback with { RemoteIp = null }]
    ];

    public static IEnumerable<object[]> UnknownHostCallers =>
    [
        [Caller.Loopback with { Host = "evil.example" }],
        [Caller.Loopback with { Host = "127.0.0.1.evil.example" }],
        [Caller.Loopback with { Host = "192.168.1.99" }],
        [Caller.Loopback with { Host = "" }]
    ];

    public static IEnumerable<object[]> KnownHostCallers =>
    [
        [Caller.Loopback with { Host = "127.0.0.1:47821" }],
        [Caller.Loopback with { Host = "LocalHost:47821" }],
        [Caller.Loopback with { Host = "192.168.1.10" }],
        [Caller.Loopback with { Host = "192.168.1.10:47821" }]
    ];

    [TestInitialize]
    public void Setup()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "FrameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _deviceStore = new DeviceRecordStore(Path.Combine(_tempDirectory, "paired-devices.json"));
        _now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        _pairingEngine = new PairingEngine(_deviceStore, () => _now);
        _pipeline = BuildPipeline(_deviceStore, LanOptions());
    }

    [TestCleanup]
    public void TearDown()
    {
        _pairingEngine.CancelPairingSession();
        if (Directory.Exists(_tempDirectory))
        {
            try { Directory.Delete(_tempDirectory, true); } catch { }
        }
    }

    [TestMethod]
    [DynamicData(nameof(ScopedRoutes))]
    public async Task ScopedRoute_OnLan_RequiresExactlyItsScope(ScopedRoute route)
    {
        await AssertRequiresScope(Caller.Lan, route);
    }

    [TestMethod]
    [DynamicData(nameof(ScopedRoutes))]
    public async Task ScopedRoute_OnLoopback_IsAnonymousOnlyForReads(ScopedRoute route)
    {
        if (!route.AnonymousOnLoopback)
        {
            await AssertRequiresScope(Caller.Loopback, route);
            return;
        }

        HttpContext context = await Send(Caller.Loopback.Call(route.Call));
        Assert.IsTrue(_reachedEndpoint);
        Assert.AreEqual(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.IsFalse(context.Items.ContainsKey("PairedDevice"));
    }

    [TestMethod]
    [DynamicData(nameof(UnmatchedRoutes))]
    public async Task UnmatchedRequest_IsDeniedWithoutPairedDevice_EvenOnLoopback(Endpoint call)
    {
        await AssertRejected(Caller.Loopback.Call(call), Rejection.Unauthorized);
        await AssertRejected(Caller.Lan.Call(call), Rejection.Unauthorized);

        var device = AddDevice();
        await AssertAuthorized(Caller.Lan.Call(call, device), device);
    }

    [TestMethod]
    [DynamicData(nameof(PartlyLoopbackCallers))]
    public async Task LoopbackExemption_NeedsBothEndsOnLoopback(Caller caller)
    {
        await AssertRejected(caller.Call(Endpoint.Status), Rejection.Unauthorized);
    }

    [TestMethod]
    public async Task LoopbackExemption_AcceptsIPv6Loopback()
    {
        await Send((Caller.Loopback with { LocalIp = "::1", RemoteIp = "::1" }).Call(Endpoint.Status));

        Assert.IsTrue(_reachedEndpoint);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Basic abc")]
    [DataRow("Bearer")]
    [DataRow("Bearer    ")]
    [DataRow("Bearer unknown-credential")]
    public async Task UnusableAuthorizationHeader_IsUnauthorized(string header)
    {
        AddDevice(CompanionScopes.ReadStatus);
        HttpContext context = Caller.Lan.Call(Endpoint.Status);
        context.Request.Headers.Authorization = header;

        await AssertRejected(context, Rejection.Unauthorized);
    }

    [TestMethod]
    public async Task FaultedDeviceStore_RejectsEveryCredential()
    {
        var device = AddDevice(CompanionScopes.ReadStatus);
        string storePath = Path.Combine(_tempDirectory, "corrupted.json");
        File.WriteAllText(storePath, "not json");
        _pipeline = BuildPipeline(new DeviceRecordStore(storePath), LanOptions());

        await AssertRejected(Caller.Lan.Call(Endpoint.Status, device), Rejection.Unauthorized);
    }

    [TestMethod]
    public async Task SchemeAndScopeComparisons_IgnoreCase()
    {
        var device = AddDevice(CompanionScopes.ReadStatus.ToUpperInvariant());
        HttpContext context = Caller.Lan.Call(Endpoint.Status);
        context.Request.Headers.Authorization = $"bearer {device.Token}";

        await AssertAuthorized(context, device);
    }

    [TestMethod]
    [DynamicData(nameof(UnknownHostCallers))]
    public async Task UnknownHost_IsRejectedBeforeAnyRoute(Caller caller)
    {
        var device = AddDevice(CompanionScopes.KnownScopes.ToArray());

        await AssertRejected(caller.Call(Endpoint.Status, device), Rejection.InvalidHost);
    }

    [TestMethod]
    [DynamicData(nameof(KnownHostCallers))]
    public async Task KnownHost_IsAccepted(Caller caller)
    {
        await Send(caller.Call(Endpoint.Status));

        Assert.IsTrue(_reachedEndpoint);
    }

    [TestMethod]
    public async Task LanHost_IsRejectedWhenLanIsDisabled()
    {
        _pipeline = BuildPipeline(_deviceStore, LanOptions() with { LanEnabled = false });

        await AssertRejected(Caller.Lan.Call(Endpoint.Status), Rejection.InvalidHost);
    }

    [TestMethod]
    public async Task Pairing_IsRejectedOutsideThePairingWindow()
    {
        await AssertRejected(Caller.Lan.Call(Endpoint.PairingRequest), Rejection.PairingClosed);

        OpenPairingWindow();
        _now = _now.AddMinutes(4);

        await AssertRejected(Caller.Lan.Call(Endpoint.PairingRequest), Rejection.PairingClosed);
    }

    public static IEnumerable<object[]> PairingCalls =>
    [
        [Endpoint.PairingRequest],
        [new Endpoint { Method = "GET", Path = "/API/V1/Pairing/Request/" }]
    ];

    [TestMethod]
    [DynamicData(nameof(PairingCalls))]
    public async Task Pairing_IsAnonymousWhileTheWindowIsOpen(Endpoint call)
    {
        OpenPairingWindow();

        HttpContext context = await Send(Caller.Lan.Call(call));

        Assert.IsTrue(_reachedEndpoint);
        Assert.IsFalse(context.Items.ContainsKey("PairedDevice"));
    }

    [TestMethod]
    public async Task Pairing_IsRateLimitedPerClientAddress()
    {
        // Requests outside the window must not use up attempts.
        for (int i = 0; i < 6; i++)
        {
            await Send(Caller.Lan.Call(Endpoint.PairingRequest));
        }

        OpenPairingWindow();
        for (int i = 0; i < 5; i++)
        {
            _reachedEndpoint = false;
            await Send(Caller.Lan.Call(Endpoint.PairingRequest));
            Assert.IsTrue(_reachedEndpoint, $"Attempt {i + 1} must pass.");
        }

        await AssertRejected(Caller.Lan.Call(Endpoint.PairingRequest), Rejection.TooManyPairingAttempts);

        await Send((Caller.Lan with { RemoteIp = "192.168.1.21" }).Call(Endpoint.PairingRequest));
        Assert.IsTrue(_reachedEndpoint);
    }

    private static IEnumerable<string[]> Rows(string table) =>
        table
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(row => row.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static CompanionOptions LanOptions() =>
        new() { Enabled = true, LanEnabled = true, LanAddress = Caller.Lan.LocalIp, Port = Port };

    private void OpenPairingWindow() => _pairingEngine.StartPairingSession(Caller.Lan.Host, Port);

    private RequestDelegate BuildPipeline(DeviceRecordStore store, CompanionOptions options)
    {
        var services = new ServiceCollection()
            .AddSingleton(store)
            .AddSingleton(_pairingEngine)
            .AddSingleton(options)
            .AddSingleton(new PairingRateLimiter(5, TimeSpan.FromMinutes(1), () => _now))
            .BuildServiceProvider();

        var app = new ApplicationBuilder(services);
        app.UseMiddleware<CompanionAuthMiddleware>();
        app.Run(_ =>
        {
            _reachedEndpoint = true;
            return Task.CompletedTask;
        });

        RequestDelegate pipeline = app.Build();
        return context =>
        {
            context.RequestServices = services;
            return pipeline(context);
        };
    }

    private TestDevice AddDevice(params string[] scopes)
    {
        var device = new TestDevice { Id = Guid.NewGuid(), Token = $"cred_{Guid.NewGuid():N}" };
        Assert.IsTrue(_deviceStore.AddDevice(new PairedDeviceRecord
        {
            Id = device.Id,
            DisplayName = "Test Device",
            CredentialHash = PairingEngine.HashCredential(device.Token),
            Scopes = scopes.ToList()
        }));
        return device;
    }

    private async Task<HttpContext> Send(HttpContext context)
    {
        await _pipeline(context);
        return context;
    }

    private async Task AssertRequiresScope(Caller caller, ScopedRoute route)
    {
        await AssertRejected(caller.Call(route.Call), Rejection.Unauthorized);

        var other = AddDevice(CompanionScopes.KnownScopes.Where(s => s != route.Scope).ToArray());
        await AssertRejected(caller.Call(route.Call, other), Rejection.Forbidden);

        var device = AddDevice(route.Scope);
        await AssertAuthorized(caller.Call(route.Call, device), device);
    }

    private async Task AssertRejected(HttpContext context, Rejection expected)
    {
        _reachedEndpoint = false;
        var lastUsedBefore = _deviceStore.Devices.Select(d => d.LastUsedAtUtc).ToList();
        await Send(context);

        Assert.IsFalse(_reachedEndpoint, "A rejected request must not reach the endpoint.");
        Assert.AreEqual(expected.StatusCode, context.Response.StatusCode);
        Assert.AreEqual(expected.Body, Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray()));
        Assert.IsFalse(context.Items.ContainsKey("PairedDevice"));
        CollectionAssert.AreEqual(lastUsedBefore, _deviceStore.Devices.Select(d => d.LastUsedAtUtc).ToList());
    }

    private async Task AssertAuthorized(HttpContext context, TestDevice device)
    {
        _reachedEndpoint = false;
        await Send(context);

        Assert.IsTrue(_reachedEndpoint);
        Assert.AreEqual(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.AreEqual(device.Id, ((PairedDeviceRecord)context.Items["PairedDevice"]!).Id);
        Assert.IsNotNull(_deviceStore.GetDeviceById(device.Id)!.LastUsedAtUtc);
    }

    public sealed record Endpoint
    {
        public required string Method { get; init; }

        public required string Path { get; init; }

        public static Endpoint Status { get; } = new() { Method = "GET", Path = "/api/v1/status" };

        public static Endpoint PairingRequest { get; } = new() { Method = "POST", Path = "/api/v1/pairing/request" };
    }

    public sealed record ScopedRoute
    {
        public required Endpoint Call { get; init; }

        public required string Scope { get; init; }

        public required bool AnonymousOnLoopback { get; init; }
    }

    public sealed record TestDevice
    {
        public required Guid Id { get; init; }

        public required string Token { get; init; }
    }

    public sealed record Caller
    {
        public required string? LocalIp { get; init; }

        public required string? RemoteIp { get; init; }

        public required string Host { get; init; }

        public static Caller Lan { get; } =
            new() { LocalIp = "192.168.1.10", RemoteIp = "192.168.1.20", Host = "192.168.1.10" };

        public static Caller Loopback { get; } =
            new() { LocalIp = "127.0.0.1", RemoteIp = "127.0.0.1", Host = "127.0.0.1" };

        public HttpContext Call(Endpoint endpoint, TestDevice? device = null)
        {
            var context = new DefaultHttpContext();
            context.Request.Method = endpoint.Method;
            context.Request.Path = endpoint.Path;
            context.Request.Host = new HostString(Host);
            context.Connection.LocalIpAddress = LocalIp is null ? null : IPAddress.Parse(LocalIp);
            context.Connection.RemoteIpAddress = RemoteIp is null ? null : IPAddress.Parse(RemoteIp);
            context.Response.Body = new MemoryStream();
            if (device != null)
            {
                context.Request.Headers.Authorization = $"Bearer {device.Token}";
            }
            return context;
        }
    }

    public sealed record Rejection
    {
        public required int StatusCode { get; init; }

        public string Body { get; init; } = "";

        public static Rejection Unauthorized { get; } = new() { StatusCode = StatusCodes.Status401Unauthorized };

        public static Rejection Forbidden { get; } = new() { StatusCode = StatusCodes.Status403Forbidden };

        public static Rejection InvalidHost { get; } =
            new() { StatusCode = StatusCodes.Status400BadRequest, Body = "Invalid Host header." };

        public static Rejection PairingClosed { get; } =
            new() { StatusCode = StatusCodes.Status400BadRequest, Body = "Pairing window is not active." };

        public static Rejection TooManyPairingAttempts { get; } =
            new() { StatusCode = StatusCodes.Status429TooManyRequests, Body = "Too many pairing attempts." };
    }
}
