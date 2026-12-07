using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OnyxChat;

/// <summary>
/// Локальный HTTP-канал управления клиентом для разработки и агентов.
/// Включается только переменной ONYX_AUTOMATION_PORT или ключом --automation [порт].
/// Слушает строго 127.0.0.1 и умеет: state, elements, screenshot, invoke, call, set, click.
/// </summary>
public sealed class AutomationServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly MainWindow _window;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();

    public AutomationServer(MainWindow window, int port)
    {
        _window = window;
        _listener = new TcpListener(IPAddress.Loopback, port);
    }

    public void Start()
    {
        _listener.Start();
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token);
            }
            catch
            {
                break;
            }
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        using (var stream = client.GetStream())
        {
            try
            {
                var request = await ReadRequestAsync(stream);
                var path = request.Path.Split('?')[0];
                var (status, contentType, body) = await DispatchAsync(request.Method, path, request.Body);
                var header = $"HTTP/1.1 {status} {StatusText(status)}\r\n" +
                             $"Content-Type: {contentType}\r\n" +
                             $"Content-Length: {body.Length}\r\n" +
                             "Cache-Control: no-store\r\n" +
                             "Connection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
                await stream.WriteAsync(body);
                await stream.FlushAsync();
            }
            catch
            {
                // клиент мог отвалиться — это нормально
            }
        }
    }

    private async Task<(int Status, string ContentType, byte[] Body)> DispatchAsync(
        string method, string path, string body)
    {
        try
        {
            if (method == "GET" && path == "/health")
                return JsonResult(new { ok = true, app = "OnyxChat", automation = true });

            if (method == "GET" && path == "/state")
                return JsonResult(_window.AutomationState());

            if (method == "GET" && path == "/elements")
                return JsonResult(_window.AutomationElements());

            if (method == "GET" && path == "/screenshot")
                return (200, "image/png", CaptureWindow());

            if (method == "POST" && path == "/invoke")
            {
                using var doc = JsonDocument.Parse(body);
                var name = doc.RootElement.GetProperty("name").GetString() ?? "";
                _window.AutomationInvoke(name);
                return JsonResult(new { ok = true, invoked = name });
            }

            if (method == "POST" && path == "/call")
            {
                using var doc = JsonDocument.Parse(body);
                var call = doc.RootElement.GetProperty("method").GetString() ?? "";
                var args = doc.RootElement.TryGetProperty("args", out var a) ? a : default;
                await _window.AutomationCallAsync(call, args);
                return JsonResult(new { ok = true, called = call });
            }

            if (method == "POST" && path == "/set")
            {
                using var doc = JsonDocument.Parse(body);
                var prop = doc.RootElement.GetProperty("path").GetString() ?? "";
                var value = doc.RootElement.TryGetProperty("value", out var v) ? v : default;
                _window.AutomationSet(prop, value);
                return JsonResult(new { ok = true, path = prop });
            }

            if (method == "POST" && path == "/click")
            {
                using var doc = JsonDocument.Parse(body);
                var x = doc.RootElement.GetProperty("x").GetDouble();
                var y = doc.RootElement.GetProperty("y").GetDouble();
                var target = _window.AutomationClickAt(x, y);
                return JsonResult(new { ok = true, target });
            }

            return JsonResult(new { ok = false, error = "not_found", path }, 404);
        }
        catch (Exception ex)
        {
            return JsonResult(new { ok = false, error = ex.GetType().Name, message = ex.Message }, 400);
        }
    }

    private static (int, string, byte[]) JsonResult(object value, int status = 200)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonOptions));
        return (status, "application/json; charset=utf-8", bytes);
    }

    private static string StatusText(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        404 => "Not Found",
        _ => "OK",
    };

    private byte[] CaptureWindow()
    {
        return _window.Dispatcher.Invoke(() =>
        {
            if (_window.WindowState == WindowState.Minimized)
                _window.WindowState = WindowState.Normal;
            _window.UpdateLayout();

            var width = Math.Max(1, (int)Math.Ceiling(_window.ActualWidth));
            var height = Math.Max(1, (int)Math.Ceiling(_window.ActualHeight));
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(_window);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        });
    }

    private static async Task<(string Method, string Path, string Body)> ReadRequestAsync(NetworkStream stream)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var headerEnd = -1;

        while (headerEnd < 0)
        {
            var read = await stream.ReadAsync(chunk);
            if (read <= 0) return ("GET", "/", "");
            buffer.Write(chunk, 0, read);
            var all = buffer.GetBuffer();
            headerEnd = IndexOfHeaderEnd(all, (int)buffer.Length);
        }

        var raw = buffer.ToArray();
        var head = Encoding.ASCII.GetString(raw, 0, headerEnd);
        var lines = head.Split("\r\n");
        var parts = lines[0].Split(' ');
        var method = parts.Length > 0 ? parts[0] : "GET";
        var path = parts.Length > 1 ? parts[1] : "/";

        var contentLength = 0;
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            if (line[..colon].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                int.TryParse(line[(colon + 1)..].Trim(), out contentLength);
        }

        var bodyOffset = headerEnd + 4;
        var bodyBytes = new MemoryStream();
        if (raw.Length > bodyOffset)
            bodyBytes.Write(raw, bodyOffset, raw.Length - bodyOffset);

        var remaining = contentLength - (int)bodyBytes.Length;
        while (remaining > 0)
        {
            var read = await stream.ReadAsync(chunk);
            if (read <= 0) break;
            bodyBytes.Write(chunk, 0, read);
            remaining -= read;
        }

        return (method, path, Encoding.UTF8.GetString(bodyBytes.ToArray()));
    }

    private static int IndexOfHeaderEnd(byte[] data, int length)
    {
        for (var i = 0; i + 3 < length; i++)
        {
            if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n')
                return i;
        }
        return -1;
    }

    public void Dispose()
    {
        try
        {
            _cts.Cancel();
            _listener.Stop();
        }
        catch
        {
            // ignore
        }
        _cts.Dispose();
    }
}
