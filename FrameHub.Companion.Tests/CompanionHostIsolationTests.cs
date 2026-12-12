using System.Net;
using System.Net.Sockets;
using FrameHub.Companion;
using FrameHub.Companion.Models;
using FrameHub.Companion.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Companion.Tests;

/// <summary>
/// ASP.NET configuration meant for other projects on a developer machine must not reshape the
/// Companion host. The variables are process-wide, so these tests run alone.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CompanionHostIsolationTests
{
    [TestMethod]
    public async Task KestrelEndpointVariables_DoNotAddListeners()
    {
        int extraPort = FreePort();
        using var variable = new TemporaryVariable("Kestrel__Endpoints__Extra__Url", $"http://127.0.0.1:{extraPort}");
        await using var server = new CompanionServer();

        Assert.IsTrue(await server.StartAsync(new CompanionOptions { Enabled = true, Port = FreePort() }));

        using var probe = new TcpClient();
        await Assert.ThrowsExceptionAsync<SocketException>(() => probe.ConnectAsync(IPAddress.Loopback, extraPort));
    }

    [TestMethod]
    public async Task DevelopmentEnvironmentVariable_DoesNotExposeExceptionDetails()
    {
        using var variable = new TemporaryVariable("ASPNETCORE_ENVIRONMENT", "Development");
        await using var server = new CompanionServer();
        server.ConfigureLibraryProvider(new FaultingLibraryProvider());
        int port = FreePort();
        Assert.IsTrue(await server.StartAsync(new CompanionOptions { Enabled = true, Port = port }));

        using var client = new HttpClient();
        HttpResponseMessage response = await client.GetAsync($"http://127.0.0.1:{port}/api/v1/library");

        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.IsFalse(body.Contains(FaultingLibraryProvider.Detail, StringComparison.Ordinal), body);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class TemporaryVariable : IDisposable
    {
        private readonly string _name;
        private readonly string? _previous;

        public TemporaryVariable(string name, string value)
        {
            _name = name;
            _previous = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(_name, _previous);
    }

    private sealed class FaultingLibraryProvider : ICompanionLibraryProvider
    {
        public const string Detail = "synthetic-internal-detail";

        public Task<IReadOnlyList<CompanionLibraryItemDto>> GetLibraryItemsAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Detail);

        public Task<CompanionLaunchResultDto> LaunchItemAsync(string id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Detail);

        public Task<CompanionLibraryIconResult?> GetItemIconAsync(string id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Detail);
    }
}
