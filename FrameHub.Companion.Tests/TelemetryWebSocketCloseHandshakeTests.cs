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
        using var socket = new CloseDuringSendWebSocket();

        await RunAsync(socket);

        Assert.IsFalse(socket.Aborted, "A pending send must not be cancelled by the client's close frame.");
        Assert.AreEqual(WebSocketState.Closed, socket.State);
    }

    [TestMethod]
    public async Task RevokedScope_StopsSendingAndLetsTheClientAnswerTheCloseFrame()
    {
        using var socket = new RevokedWhileConnectedWebSocket();

        await RunAsync(socket);

        Assert.AreEqual(1, socket.Sends, "No telemetry may be sent after the scope is revoked.");
        Assert.IsFalse(socket.Aborted, "Cancelling the pending receive would abort the close handshake.");
        Assert.AreEqual(WebSocketState.Closed, socket.State);
    }

    private static async Task RunAsync(FakeSocket socket)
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
            socket.Revoke = () => deviceStore.RevokeScope(device.Id, CompanionScopes.ReadTelemetry);

            var ticketStore = new WebSocketTicketStore(() => DateTimeOffset.UtcNow);
            string ticket = ticketStore.IssueTicket(device.Id, TimeSpan.FromSeconds(30));

            var context = new DefaultHttpContext();
            context.Features.Set<IHttpWebSocketFeature>(new FakeWebSocketFeature(socket));
            context.Request.Headers["Sec-WebSocket-Protocol"] = $"framehub.v1, ticket.{ticket}";

            await TelemetryWebSocketHandler
                .HandleWebSocketRequestAsync(context, ticketStore, deviceStore, new EmptySnapshotProvider())
                .WaitAsync(TimeSpan.FromSeconds(10));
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

    /// <summary>As with a real .NET WebSocket, cancelling a pending operation aborts the connection.</summary>
    private abstract class FakeSocket : WebSocket
    {
        protected WebSocketState CurrentState = WebSocketState.Open;

        public Action Revoke { get; set; } = () => { };
        public bool Aborted { get; private set; }
        public override WebSocketState State => CurrentState;
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override string? SubProtocol => "framehub.v1";

        protected async Task AbortWhenCancelled(Task pending, CancellationToken cancellationToken)
        {
            try
            {
                await pending.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Abort();
                throw;
            }
        }

        protected static WebSocketReceiveResult CloseFrame() => new(0, WebSocketMessageType.Close, true);

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            CurrentState = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
            => CloseAsync(closeStatus, statusDescription, cancellationToken);

        public override void Abort()
        {
            Aborted = true;
            CurrentState = WebSocketState.Aborted;
        }

        public override void Dispose()
        {
        }
    }

    /// <summary>The client's close frame arrives while the first send is still pending.</summary>
    private sealed class CloseDuringSendWebSocket : FakeSocket
    {
        private readonly TaskCompletionSource _sendStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            await _sendStarted.Task.WaitAsync(cancellationToken);
            CurrentState = WebSocketState.CloseReceived;
            return CloseFrame();
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            _sendStarted.TrySetResult();
            return AbortWhenCancelled(Task.Delay(200, CancellationToken.None), cancellationToken);
        }
    }

    /// <summary>The scope is revoked after the first frame; the client answers the close shortly after.</summary>
    private sealed class RevokedWhileConnectedWebSocket : FakeSocket
    {
        private readonly TaskCompletionSource _closeSent = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Sends { get; private set; }

        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            await AbortWhenCancelled(AnswerToClose(), cancellationToken);
            CurrentState = WebSocketState.Closed;
            return CloseFrame();
        }

        private async Task AnswerToClose()
        {
            await _closeSent.Task;
            await Task.Delay(100);
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            Sends++;
            Revoke();
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            CurrentState = WebSocketState.CloseSent;
            _closeSent.TrySetResult();
            return Task.CompletedTask;
        }
    }
}
