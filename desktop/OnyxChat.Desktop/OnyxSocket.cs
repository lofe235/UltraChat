using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace OnyxChat;

/// <summary>
/// Живое соединение с сервером. Держит WebSocket, шлёт hello, пингует,
/// переподключается с нарастающей паузой и отдаёт кадры наружу.
/// </summary>
public sealed class OnyxSocket : IAsyncDisposable
{
    private readonly Uri _uri;
    private readonly string _deviceId;
    private readonly string _nickname;
    private readonly string _avatar;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private CancellationTokenSource? _cts;
    private ClientWebSocket? _socket;
    private Task? _loop;

    public OnyxSocket(string server, string token, string deviceId, string nickname, string avatar)
    {
        var builder = new UriBuilder(SessionStore.NormalizeServer(server));
        builder.Scheme = builder.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
        builder.Path = "/ws";
        builder.Query = "token=" + Uri.EscapeDataString(token ?? "");
        _uri = builder.Uri;
        _deviceId = deviceId;
        _nickname = nickname;
        _avatar = avatar;
    }

    public bool IsOnline { get; private set; }
    public bool IsStopped => _cts == null || _cts.IsCancellationRequested;

    public event Action<JsonElement>? FrameReceived;
    public event Action<bool, string>? ConnectionChanged;
    /// <summary>Соединение закрыто навсегда: истёк токен, чужое устройство или бан.</summary>
    public event Action<string>? Fatal;

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        var attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                _socket = socket;

                ConnectionChanged?.Invoke(false, "connecting");
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(15));
                    await socket.ConnectAsync(_uri, timeout.Token).ConfigureAwait(false);
                }

                await SendRawAsync(new
                {
                    v = 1,
                    type = "hello",
                    deviceId = _deviceId,
                    nickname = _nickname,
                    avatar = _avatar,
                    model = "OnyxChat Desktop",
                }).ConfigureAwait(false);

                attempt = 0;
                IsOnline = true;
                ConnectionChanged?.Invoke(true, "online");

                var ping = PingLoopAsync(socket, ct);
                await ReceiveLoopAsync(socket, ct).ConfigureAwait(false);
                try { await ping.ConfigureAwait(false); } catch { /* ignore */ }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (WebSocketException ex)
            {
                if (LooksUnauthorized(ex))
                {
                    IsOnline = false;
                    Fatal?.Invoke("auth");
                    break;
                }
            }
            catch (Exception)
            {
                // сеть отвалилась — просто попробуем ещё раз
            }
            finally
            {
                IsOnline = false;
                _socket = null;
                ConnectionChanged?.Invoke(false, "offline");
            }

            if (ct.IsCancellationRequested) break;

            attempt++;
            var delayMs = Math.Min(15_000, 900 * Math.Pow(1.6, Math.Min(attempt, 6)));
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        IsOnline = false;
        ConnectionChanged?.Invoke(false, "offline");
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();

        while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            message.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    var code = (int)(result.CloseStatus ?? WebSocketCloseStatus.NormalClosure);
                    var reason = result.CloseStatusDescription ?? "";
                    if (code == 4003) Fatal?.Invoke("device");
                    if (code == 4004) Fatal?.Invoke("banned");
                    if (code != 1000 && code != 1001 && code != 1005 && code != 4003 && code != 4004)
                        throw new WebSocketException($"closed {code} {reason}");
                    return;
                }
                if (result.MessageType == WebSocketMessageType.Binary) continue;
                message.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (message.Length == 0) continue;

            JsonElement frame;
            try
            {
                using var doc = JsonDocument.Parse(message.ToArray());
                frame = doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                continue;
            }

            try
            {
                FrameReceived?.Invoke(frame);
            }
            catch
            {
                // обработчик не должен ронять сокет
            }
        }
    }

    private async Task PingLoopAsync(ClientWebSocket socket, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            await Task.Delay(TimeSpan.FromSeconds(25), ct).ConfigureAwait(false);
            if (socket.State != WebSocketState.Open) return;
            try
            {
                await SendRawAsync(new { v = 1, type = "ping", ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() })
                    .ConfigureAwait(false);
            }
            catch
            {
                try { socket.Abort(); } catch { /* ignore */ }
                return;
            }
        }
    }

    public Task SendChatAsync(string? to, string text, string id, long ts, string kind = "text", string? media = null, double duration = 0)
        => SendRawAsync(new
        {
            v = 1,
            type = "chat",
            id,
            to,
            text,
            ts,
            kind,
            media,
            duration,
        });

    public Task SendReadAsync(string peer, long upTo)
        => SendRawAsync(new { v = 1, type = "read", peer, upTo });

    public Task SendTypingAsync(string to)
        => SendRawAsync(new { v = 1, type = "typing", to });

    public Task RequestHistoryAsync(string? peer)
        => SendRawAsync(new { v = 1, type = "history", peer = string.IsNullOrWhiteSpace(peer) ? "lobby" : peer });

    private async Task SendRawAsync(object payload)
    {
        var socket = _socket;
        if (socket == null || socket.State != WebSocketState.Open)
            throw new InvalidOperationException("Нет соединения");

        var json = JsonSerializer.Serialize(payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        await _sendLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await socket.SendAsync(
                new ArraySegment<byte>(bytes),
                WebSocketMessageType.Text,
                true,
                CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private static bool LooksUnauthorized(WebSocketException ex)
    {
        var text = ex.Message ?? "";
        return text.Contains("401", StringComparison.Ordinal)
               || text.Contains("403", StringComparison.Ordinal)
               || text.Contains("unauthorized", StringComparison.OrdinalIgnoreCase);
    }

    public async Task StopAsync()
    {
        try
        {
            _cts?.Cancel();
            var socket = _socket;
            if (socket is { State: WebSocketState.Open })
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", timeout.Token)
                        .ConfigureAwait(false);
                }
                catch
                {
                    // закрываем принудительно
                }
            }
            try { socket?.Abort(); } catch { /* ignore */ }
            if (_loop != null)
            {
                try { await Task.WhenAny(_loop, Task.Delay(1500)).ConfigureAwait(false); } catch { /* ignore */ }
            }
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _socket = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _sendLock.Dispose();
    }
}
