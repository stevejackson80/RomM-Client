using System.Net;
using System.Net.Sockets;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Audio;

/// <summary>
/// A tiny loopback-only HTTP server that lets a media player stream a file from the RomM server.
/// Players such as Windows' MediaPlayer can't send an Authorization header, so they are pointed at
/// <c>http://127.0.0.1:port/s/token/name.mp3</c> instead; this proxy adds the login, forwards byte-range requests
/// (so seeking works) and streams the response back. Nothing is written to disk.
///
/// Safety: it only listens on 127.0.0.1, only serves server paths that were explicitly registered (each behind an
/// unguessable token), and only answers GET and HEAD.
/// </summary>
public sealed class LocalStreamProxy : IDisposable
{
    private readonly Func<RommApiClient?> _client;
    private readonly Dictionary<string, string> _routes = new();
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private HttpListener? _listener;
    private int _port;

    public LocalStreamProxy(Func<RommApiClient?> client) => _client = client;

    /// <summary>Port the proxy is listening on (0 until the first <see cref="Register"/>).</summary>
    public int Port => _port;

    /// <summary>Returns a loopback URL that streams <paramref name="serverPath"/> (e.g. a RomM content path).</summary>
    public Uri Register(string serverPath, string fileName)
    {
        EnsureStarted();
        var token = Guid.NewGuid().ToString("N");
        lock (_gate) _routes[token] = serverPath;
        // The file name goes last so players that sniff the type from the extension (.mp3, .flac) get it right.
        return new Uri($"http://127.0.0.1:{_port}/s/{token}/{Uri.EscapeDataString(fileName)}");
    }

    private void EnsureStarted()
    {
        lock (_gate)
        {
            if (_listener != null) return;
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var port = FreePort();
                var listener = new HttpListener();
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                try { listener.Start(); }
                catch (HttpListenerException) { listener.Close(); continue; } // someone grabbed the port: try another
                _listener = listener;
                _port = port;
                _ = Task.Run(() => AcceptLoopAsync(listener));
                return;
            }
            throw new InvalidOperationException("Could not open a local port for audio streaming.");
        }
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private async Task AcceptLoopAsync(HttpListener listener)
    {
        while (!_cts.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch (Exception) { return; } // listener closed
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx)
    {
        var res = ctx.Response;
        try
        {
            var method = ctx.Request.HttpMethod;
            if (method is not ("GET" or "HEAD")) { res.StatusCode = 405; return; }

            // /s/{token}/{name}
            var parts = ctx.Request.Url!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string? serverPath = null;
            if (parts is ["s", var token, _]) lock (_gate) _routes.TryGetValue(token, out serverPath);
            if (serverPath is null) { res.StatusCode = 404; return; }

            var client = _client();
            if (client is null) { res.StatusCode = 503; return; }

            using var upstream = await client.OpenAsync(serverPath, ctx.Request.Headers["Range"], method == "HEAD", _cts.Token);

            res.StatusCode = (int)upstream.StatusCode;
            res.ContentType = ContentTypeFor(parts[2], upstream.Content.Headers.ContentType?.MediaType);
            res.AddHeader("Accept-Ranges", "bytes");
            if (upstream.Content.Headers.ContentRange is { } range) res.AddHeader("Content-Range", range.ToString());
            if (upstream.Content.Headers.ContentLength is { } length) res.ContentLength64 = length;
            if (!upstream.IsSuccessStatusCode || method == "HEAD") return;

            await using var body = await upstream.Content.ReadAsStreamAsync(_cts.Token);
            await body.CopyToAsync(res.OutputStream, 64 * 1024, _cts.Token);
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or OperationCanceledException or RommApiException or HttpRequestException)
        {
            // The player closed the connection (seeking does this constantly) or the server went away: nothing to report.
            try { if (!res.OutputStream.CanWrite) return; res.StatusCode = 502; } catch { }
        }
        finally
        {
            try { res.Close(); } catch { }
        }
    }

    /// <summary>The server sends audio as octet-stream; players do better with a real type.</summary>
    public static string ContentTypeFor(string fileName, string? upstream) =>
        Path.GetExtension(Uri.UnescapeDataString(fileName)).ToLowerInvariant() switch
        {
            ".mp3" => "audio/mpeg",
            ".flac" => "audio/flac",
            ".ogg" or ".opus" => "audio/ogg",
            ".wav" => "audio/wav",
            ".m4a" => "audio/mp4",
            ".aac" => "audio/aac",
            ".wma" => "audio/x-ms-wma",
            _ => upstream ?? "application/octet-stream",
        };

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener?.Close(); } catch { }
        _cts.Dispose();
    }
}
