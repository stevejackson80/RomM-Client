using System.Net;
using System.Net.Sockets;
using Avalonia.Threading;
using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Desktop.Services;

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

public sealed class StreamingTests
{
    private static bool WaitFor(Func<bool> condition, int milliseconds = 8000)
    {
        DateTime until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition()) return true;
            Thread.Sleep(15);
        }
        return condition();
    }

    private static RommRom Track(int romId) => new()
    {
        Id = romId, Name = "Streamed",
        Files = [new RommRomFile { Id = 9, FileName = "stream.mp3", Category = "soundtrack", FileSizeBytes = 8611 }],
    };

    /// <summary>Points the app at a test server for the duration of a test.</summary>
    private static IDisposable ConnectedTo(string url)
    {
        AppServices svc = Fixture.Services;
        string before = svc.Settings.ServerUrl;
        svc.Settings.ServerUrl = url;
        svc.Connect();
        return new Restore(() => { svc.Settings.ServerUrl = before; svc.Connect(); });
    }

    private sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }

    [Fact]
    public void An_mp3_starts_playing_while_it_is_still_downloading_and_is_saved_when_done() => Headless.Run(() =>
    {
        using (SlowFileServer server = new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tone.mp3"))) { HoldLastChunk = true })
        {
            using (IDisposable connected = ConnectedTo(server.Url))
            {
                RommRom rom = Track(7001);
                RommRomFile track = rom.Files[0];
                string cached = Fixture.Services.Cache.AudioPath(rom, track);
                if (File.Exists(cached)) File.Delete(cached);

                FakeAudioOutput output = new();
                SoundtrackPlayer player = new(Fixture.Services, () => output) { StreamPrebufferBytes = 2000 };
                player.Play(rom);

                Assert.True(WaitFor(() => player.State == SoundtrackState.Playing));
                Assert.False(server.Finished);                                  // sound started before the last byte arrived (the last chunk is held back, so this is not a race)
                Assert.Equal("Streaming", player.Source);
                Assert.InRange(player.Duration.TotalSeconds, 0.9, 1.1);         // length known from the file's header
                server.ReleaseLastChunk();                                      // now let the download finish

                Assert.True(WaitFor(() => player.State == SoundtrackState.Stopped));
                Assert.Null(player.Error);
                Assert.InRange(output.Written, 80000, 96000);                   // about a second of stereo at 44.1 kHz (the decoder pads a little)
                Assert.True(server.Finished);
                Assert.True(Fixture.Services.Cache.IsAudioCached(rom, track));   // and now it is saved for next time (and offline)
                Assert.False(File.Exists(cached + ".part"));
            }
        }
    });

    [Fact]
    public void Stopping_while_streaming_cancels_the_download_and_keeps_no_partial_file() => Headless.Run(() =>
    {
        using (SlowFileServer server = new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tone.mp3")), delayMs: 400))
        {
            using (IDisposable connected = ConnectedTo(server.Url))
            {
                RommRom rom = Track(7002);
                string cached = Fixture.Services.Cache.AudioPath(rom, rom.Files[0]);
                if (File.Exists(cached)) File.Delete(cached);

                SoundtrackPlayer player = new(Fixture.Services, () => new FakeAudioOutput()) { StreamPrebufferBytes = 2000 };
                player.Play(rom);
                Assert.True(WaitFor(() => player.State == SoundtrackState.Playing));

                player.Stop();
                Assert.True(WaitFor(() => !File.Exists(cached + ".part"), 3000));
                Assert.False(File.Exists(cached));                              // never mistaken for a finished download
                Assert.False(server.Finished);
            }
        }
    });

    [Fact]
    public void A_server_error_is_reported_and_nothing_is_saved() => Headless.Run(() =>
    {
        using (SlowFileServer server = new([], status: 404))
        {
            using (IDisposable connected = ConnectedTo(server.Url))
            {
                RommRom rom = Track(7003);
                string cached = Fixture.Services.Cache.AudioPath(rom, rom.Files[0]);
                if (File.Exists(cached)) File.Delete(cached);

                SoundtrackPlayer player = new(Fixture.Services, () => new FakeAudioOutput());
                player.Play(rom);

                Assert.True(WaitFor(() => player.Error != null));
                Assert.Contains("404", player.Error);
                Assert.Equal(SoundtrackState.Stopped, player.State);
                Assert.False(File.Exists(cached));
                Assert.False(File.Exists(cached + ".part"));
            }
        }
    });

    [Fact]
    public void A_track_that_is_already_saved_plays_from_disk_without_asking_the_server() => Headless.Run(() =>
    {
        using (SlowFileServer server = new([]))
        {
            using (IDisposable connected = ConnectedTo(server.Url))
            {
                RommRom rom = Track(7004);
                string cached = Fixture.Services.Cache.AudioPath(rom, rom.Files[0]);
                Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
                File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tone.mp3"), cached, overwrite: true);

                SoundtrackPlayer player = new(Fixture.Services, () => new FakeAudioOutput());
                player.Play(rom);
                Assert.True(WaitFor(() => player.State == SoundtrackState.Playing));
                Assert.Equal("From cache", player.Source);
                Assert.Equal(0, server.Requests);
                player.Stop();
            }
        }
    });
}
