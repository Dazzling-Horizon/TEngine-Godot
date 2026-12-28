using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TEngine;

public sealed record GamePacket(string Type, long Sequence, JsonElement Payload);

/// <summary>HTTPS JSON and one WSS session per module. Update dispatches on the game thread.</summary>
public sealed class NetworkModule : Module, IUpdateModule
{
    public const int MaxMessage = 1024 * 1024;
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly ConcurrentQueue<Action> _events = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _send = new(1,1);
    private ClientWebSocket? _socket;
    private long _sequence;
    public bool Connected => _socket?.State == WebSocketState.Open;
    public event Action<GamePacket>? Received;
    public event Action<string>? Disconnected;

    private static void Validate(Uri uri, bool socket)
    {
        if (!uri.IsAbsoluteUri || uri.UserInfo.Length != 0 || uri.Scheme != (socket ? "wss" : "https") &&
            !(uri.IsLoopback && uri.Scheme == (socket ? "ws" : "http")))
            throw new ArgumentException("Non-loopback game endpoints must use HTTPS or WSS.");
    }

    public Task<T> GetAsync<T>(Uri url, CancellationToken ct = default) =>
        Request<T>(new HttpRequestMessage(HttpMethod.Get, url), ct);
    public Task<TResult> PostAsync<T, TResult>(Uri url, T data, CancellationToken ct = default) =>
        Request<TResult>(new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(data) }, ct);

    private async Task<T> Request<T>(HttpRequestMessage request, CancellationToken token)
    {
        using var message = request;
        Validate(message.RequestUri!, false);
        using var life = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
        life.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, life.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(life.Token);
        using var data = new MemoryStream();
        byte[] buffer = new byte[16384];
        int n;
        while ((n = await stream.ReadAsync(buffer, life.Token)) > 0)
        {
            if (data.Length + n > MaxMessage) throw new InvalidDataException("HTTP response too large.");
            data.Write(buffer, 0, n);
        }
        return JsonSerializer.Deserialize<T>(data.ToArray()) ?? throw new InvalidDataException("Empty JSON.");
    }

    public async Task ConnectAsync(Uri uri, CancellationToken ct = default)
    {
        Validate(uri,true);
        if (_socket != null) throw new InvalidOperationException("Disconnect the current socket first.");
        using var life = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
        life.CancelAfter(TimeSpan.FromSeconds(15));
        var socket = _socket = new ClientWebSocket();
        try { await socket.ConnectAsync(uri, life.Token); }
        catch { if (_socket == socket) _socket = null; socket.Dispose(); throw; }
        _ = Listen(socket, _lifetime.Token);
    }
    public async Task<long> SendAsync<T>(string type, T message, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(type) || type.Length > 128) throw new ArgumentException(nameof(type));
        var socket = _socket ?? throw new InvalidOperationException("Socket not connected.");
        using var life = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
        await _send.WaitAsync(life.Token);
        try
        {
            long sequence = ++_sequence;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new GamePacket(type, sequence, JsonSerializer.SerializeToElement(message)));
            if (bytes.Length > MaxMessage) throw new InvalidDataException("Message too large.");
            await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, life.Token);
            return sequence;
        }
        finally { _send.Release(); }
    }
    private async Task Listen(ClientWebSocket socket, CancellationToken ct)
    {
        string reason = "Remote closed";
        try
        {
            var buffer = new byte[16384];
            using var data = new MemoryStream();
            while (!ct.IsCancellationRequested && socket == _socket)
            {
                var result = await socket.ReceiveAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", ct).ConfigureAwait(false);
                    break;
                }
                if (result.MessageType != WebSocketMessageType.Text || data.Length + result.Count > MaxMessage || _events.Count >= 1024)
                    throw new InvalidDataException("Invalid or excessive socket data.");
                data.Write(buffer,0,result.Count);
                if (!result.EndOfMessage) continue;
                var packet = JsonSerializer.Deserialize<GamePacket>(data.ToArray());
                if (packet == null || string.IsNullOrWhiteSpace(packet.Type) || packet.Type.Length > 128 ||
                    packet.Payload.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("Invalid packet.");
                _events.Enqueue(() => { if (_socket == socket) Received?.Invoke(packet); });
                data.SetLength(0);
            }
        }
        catch (Exception ex) { reason = ex.Message; }
        finally
        {
            socket.Dispose();
            if (!ct.IsCancellationRequested) _events.Enqueue(() =>
            {
                if (_socket != socket) return;
                _socket = null;
                Disconnected?.Invoke(reason);
            });
        }
    }
    public void Disconnect()
    {
        var old = _socket;
        _socket = null;
        old?.Dispose();
    }
    public void Update(float delta, float realDelta)
    {
        for (int i = 0; i < 64 && _events.TryDequeue(out var notify); ++i) notify();
    }
    public override void Shutdown()
    {
        _lifetime.Cancel();
        Disconnect();
        Received = null;
        Disconnected = null;
        _events.Clear();
        _http.Dispose();
        _lifetime.Dispose();
    }
}
