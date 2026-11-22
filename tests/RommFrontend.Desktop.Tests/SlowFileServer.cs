using System.Net;
using System.Net.Sockets;

namespace RommFrontend.Desktop.Tests;

/// <summary>A tiny server that sends one file slowly (a chunk at a time), or an error, so streaming can be seen to start early.</summary>
internal sealed class SlowFileServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly byte[] _file;
    private readonly int _status;
    private readonly int _delayMs;
    private readonly CancellationTokenSource _stop = new();

    private readonly TaskCompletionSource _lastChunk = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Url { get; }
    public volatile bool Finished;
    public int Requests;

    /// <summary>
    /// Holds back the last chunk until <see cref="ReleaseLastChunk"/>, so a test can be sure the download is still going without racing
    /// the server's own speed (a loaded machine can run through a few short delays before the test looks).
    /// </summary>
    public bool HoldLastChunk { get; init; }

    public void ReleaseLastChunk() => _lastChunk.TrySetResult();

    public SlowFileServer(byte[] file, int delayMs = 40, int status = 200)
    {
        _file = file; _delayMs = delayMs; _status = status;
        for (int attempt = 0; ; attempt++)
        {
            TcpListener probe = new(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = $"http://127.0.0.1:{port}";
            _listener = new HttpListener();
            _listener.Prefixes.Add(Url + "/");
            try { _listener.Start(); break; }
            catch (HttpListenerException) when (attempt < 20) { _listener.Close(); }
        }
        _ = Task.Run(Loop);
    }

    private async Task Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { return; }
            _ = Task.Run(() => Serve(ctx));
        }
    }

    private async Task Serve(HttpListenerContext ctx)
    {
        Interlocked.Increment(ref Requests);
        try
        {
            if (_status != 200) { ctx.Response.StatusCode = _status; ctx.Response.Close(); return; }
            ctx.Response.ContentLength64 = _file.Length;
            ctx.Response.ContentType = "audio/mpeg";
            for (int offset = 0; offset < _file.Length; offset += 1500)
            {
                int n = Math.Min(1500, _file.Length - offset);
                if (HoldLastChunk && offset + n >= _file.Length) await _lastChunk.Task.WaitAsync(_stop.Token);
                await ctx.Response.OutputStream.WriteAsync(_file.AsMemory(offset, n), _stop.Token);
                await ctx.Response.OutputStream.FlushAsync(_stop.Token);
                await Task.Delay(_delayMs, _stop.Token);
            }
            ctx.Response.Close();
            Finished = true;
        }
        catch { try { ctx.Response.Abort(); } catch { } }
    }

    public void Dispose() { _stop.Cancel(); _listener.Close(); }
}
