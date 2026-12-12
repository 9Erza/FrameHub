using System.Net.WebSockets;
using FrameHub.Companion.Authentication;
using FrameHub.Companion.Handlers;
using FrameHub.Companion.Models;
using FrameHub.Companion.Pairing;
using FrameHub.Companion.Persistence;
using FrameHub.Companion.Providers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Companion.Tests;

[TestClass]
public sealed class TelemetryWebSocketCloseHandshakeTests
{
    [TestMethod]
    public async Task ClientCloseDuringPendingSend_CompletesHandshakeWithoutAbortingSocket()
    {
        string directory = Path.Combine(Path.GetTempPath(), "FrameHub.TelemetryTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var deviceStore = new DeviceRecordStore(Path.Combine(directory, "paired-devices.json"));
            var device = new PairedDeviceRecord
            {
                Id = Guid.NewGuid(),
                DisplayName = "Closing Device",
                CredentialHash = PairingEngine.HashCredential("close-token"),
                CreatedAtUtc = DateTimeOffset.UtcNow,
                Scopes = new List<string> { CompanionScopes.ReadTelemetry }
            };
            deviceStore.AddDevice(device);

            var ticketStore = new WebSocketTicketStore(() => DateTimeOffset.UtcNow);
            string ticket = ticketStore.IssueTicket(device.Id, TimeSpan.FromSeconds(30));

            using var socket = new CloseDuringSendWebSocket();
            var context = new DefaultHttpContext();
            context.Features.Set<IHttpWebSocketFeature>(new FakeWebSocketFeature(socket));
            context.Request.Headers["Sec-WebSocket-Protocol"] = $"framehub.v1, ticket.{ticket}";

            await TelemetryWebSocketHandler
                .HandleWebSocketRequestAsync(context, ticketStore, deviceStore, new EmptySnapshotProvider())
                .WaitAsync(TimeSpan.FromSeconds(10));

            Assert.IsFalse(socket.Aborted, "A pending send must not be cancelled by the client's close frame.");
            Assert.AreEqual(WebSocketState.Closed, socket.State);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private sealed class EmptySnapshotProvider : ITelemetrySnapshotProvider
    {
        public CompanionTelemetrySnapshot CurrentSnapshot { get; } = new(
            CapturedAtUtc: DateTimeOffset.UtcNow,
            Hardware: null,
            CurrentGame: null,
            HardwareMonitor: new HardwareMonitoringStatusDto(Enabled: false, Active: false));
    }

    private sealed class FakeWebSocketFeature(WebSocket socket) : IHttpWebSocketFeature
    {
        public bool IsWebSocketRequest => true;

        public Task<WebSocket> AcceptAsync(WebSocketAcceptContext context) => Task.FromResult(socket);
    }

    /// <summary>
    /// The client's close frame arrives while the first send is still pending. As with a real
    /// .NET WebSocket, cancelling that send aborts the connection.
    /// </summary>
    private sealed class CloseDuringSendWebSocket : WebSocket
    {
        private readonly TaskCompletionSource _sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private WebSocketState _state = WebSocketState.Open;

        public bool Aborted { get; private set; }
        public override WebSocketState State => _state;
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override string? SubProtocol => "framehub.v1";

        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            await _sendStarted.Task.WaitAsync(cancellationToken);
            _state = WebSocketState.CloseReceived;
            return new WebSocketReceiveResult(0, WebSocketMessageType.Close, true);
        }

        public override async Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            _sendStarted.TrySetResult();
            try
            {
                await Task.Delay(200, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Abort();
                throw;
            }
        }

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
            => CloseAsync(closeStatus, statusDescription, cancellationToken);

        public override void Abort()
        {
            Aborted = true;
            _state = WebSocketState.Aborted;
        }

        public override void Dispose()
        {
        }
    }
}
