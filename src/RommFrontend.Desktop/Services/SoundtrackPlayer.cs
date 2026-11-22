using Avalonia.Threading;
using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Audio;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Input;

namespace RommFrontend.Desktop.Services;

public enum SoundtrackState { Stopped, Loading, Playing, Paused }

/// <summary>
/// Plays a game's soundtrack (the audio files RomM stores beside the game) on this computer.
/// A track is saved into the cache the first time it is played (and plays from there afterwards, which also works offline);
/// multi-track soundtracks play one after another. It decodes with managed code and sends the sound to SDL3, so it works the
/// same on Windows and Linux. Formats: MP3, OGG and WAV.
/// </summary>
internal sealed class SoundtrackPlayer : IDisposable
{
    private const float Volume = 0.85f;

    private readonly AppServices _svc;
    private readonly Func<IAudioOutput> _makeOutput;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private IReadOnlyList<RommRomFile> _tracks = [];
    private int _generation;                 // bumped on every open/stop so late results from an old track are ignored
    private CancellationTokenSource? _cts;   // stops the playback thread and any download for the current track
    private volatile bool _paused;
    private long _positionTicks, _durationTicks;   // written by the playback thread, read on the UI thread

    public SoundtrackPlayer(AppServices svc, Func<IAudioOutput>? makeOutput = null)
    {
        _svc = svc;
        _makeOutput = makeOutput ?? (() => new SdlAudioOutput());
        _tick.Tick += (_, _) => Refresh();
    }

    public RommRom? Rom { get; private set; }
    public RommRomFile? Track { get; private set; }
    public int TrackIndex { get; private set; }
    public int TrackCount => _tracks.Count;
    public SoundtrackState State { get; private set; } = SoundtrackState.Stopped;
    public TimeSpan Position { get; private set; }
    public TimeSpan Duration { get; private set; }

    /// <summary>How the current track is being delivered: "Downloading to cache" or "From cache". Empty when stopped.</summary>
    public string Source { get; private set; } = "";
    public string? Error { get; private set; }

    public event Action? Changed;

    public bool IsActive => State != SoundtrackState.Stopped;
    public bool IsFor(RommRom rom) => IsActive && Rom?.Id == rom.Id;

    /// <summary>Starts the soundtrack from its first playable track (replacing anything already playing).</summary>
    public void Play(RommRom rom)
    {
        IReadOnlyList<RommRomFile> tracks = RomFiles.Soundtrack(rom);
        if (tracks.Count == 0) return;
        Stop();

        List<RommRomFile> playable = tracks.Where(t => PcmSources.IsSupported(t.FileName)).ToList();
        Rom = rom;
        Error = null;
        if (playable.Count == 0)
        {
            Fail($"This soundtrack's format isn't supported on this system yet (supported: {PcmSources.SupportedText}).");
            return;
        }
        _tracks = playable;
        Open(0);
    }

    public void TogglePause()
    {
        switch (State)
        {
            case SoundtrackState.Playing: _paused = true; State = SoundtrackState.Paused; break;
            case SoundtrackState.Paused: _paused = false; State = SoundtrackState.Playing; break;
            default: return;
        }
        Raise();
    }

    public void Stop()
    {
        _generation++;
        _cts?.Cancel();
        _cts = null;
        _paused = false;
        _tick.Stop();
        State = SoundtrackState.Stopped;
        Source = "";
        Position = Duration = TimeSpan.Zero;
        Raise();
    }

    // ------------------------------------------------------------------ track handling

    private void Open(int index)
    {
        _generation++;
        int generation = _generation;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _paused = false;
        TrackIndex = index;
        Track = _tracks[index];
        Position = Duration = TimeSpan.Zero;
        Interlocked.Exchange(ref _positionTicks, 0);
        Interlocked.Exchange(ref _durationTicks, 0);
        State = SoundtrackState.Loading;
        Error = null;

        RommRom rom = Rom!;
        RommRomFile track = Track;
        if (_svc.Cache.IsAudioCached(rom, track))
        {
            Source = "From cache";
            string cached = _svc.Cache.AudioPath(rom, track);
            StartPlayback(() => PcmSources.Open(cached), generation, _cts.Token);
        }
        else if (_svc.Client is null)
        {
            Fail("Not connected to the server, and this soundtrack isn't saved for offline play.");
            return;
        }
        else if (PcmSources.CanStream(track.FileName))
        {
            Source = "Streaming";
            _ = StreamThenPlayAsync(generation, rom, track, _cts.Token);
        }
        else
        {
            Source = "Downloading to cache";
            _ = DownloadThenPlayAsync(generation, rom, track, _cts.Token);
        }
        Raise();
    }

    /// <summary>How much of an MP3 to have before it starts (about ten seconds of a typical file); tests make it small.</summary>
    internal long StreamPrebufferBytes { get; set; } = 160 * 1024;

    /// <summary>
    /// Starts playing an MP3 as soon as the first part has arrived while the rest keeps downloading into the cache, so the
    /// next play (or an offline one) comes from disk.
    /// </summary>
    private async Task StreamThenPlayAsync(int generation, RommRom rom, RommRomFile track, CancellationToken ct)
    {
        ProgressiveDownload? download = null;
        try
        {
            RommApiClient client = _svc.Client ?? throw new InvalidOperationException("Not connected to the server.");
            string path = _svc.Cache.AudioServerPath(rom, track);
            download = ProgressiveDownload.Start(async token =>
            {
                HttpResponseMessage response = await client.OpenAsync(path, null, headOnly: false, token);
                if (!response.IsSuccessStatusCode)
                {
                    string status = $"{(int)response.StatusCode} {response.ReasonPhrase}";
                    response.Dispose();
                    throw new RommApiException($"The server couldn't send this track ({status}).");
                }
                return (await response.Content.ReadAsStreamAsync(token), response.Content.Headers.ContentLength);
            }, _svc.Cache.AudioPath(rom, track), ct);

            ProgressiveDownload started = download;
            bool enough = await Task.Run(() => started.WaitForBytes(StreamPrebufferBytes, TimeSpan.FromSeconds(30)), ct);
            if (generation != _generation) return;   // the player moved on while we were buffering
            if (!enough)
            {
                await started.Completion;   // a failure says why; otherwise the server was just too slow
                Fail(started.Error?.Message ?? "The server took too long to send this track.");
                return;
            }

            TimeSpan? duration = Mp3Info.EstimateDuration(started.PeekHead(64 * 1024), started.Total);
            StartPlayback(() => PcmSources.OpenMp3Stream(started.OpenReader(), duration), generation, ct);
            Raise();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (generation == _generation)
        {
            download?.Cancel();
            Fail(ex.Message);
        }
    }

    private async Task DownloadThenPlayAsync(int generation, RommRom rom, RommRomFile track, CancellationToken ct)
    {
        try
        {
            string path = await _svc.Cache.EnsureAudioAsync(rom, track, null, ct);
            if (generation != _generation) return;   // the player moved on while we were downloading
            Source = "From cache";
            StartPlayback(() => PcmSources.Open(path), generation, ct);
            Raise();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (generation == _generation)
        {
            Fail(ex.Message);
        }
    }

    private void StartPlayback(Func<IPcmSource> open, int generation, CancellationToken ct)
    {
        _tick.Start();
        Thread thread = new(() => PlaybackLoop(open, generation, ct)) { IsBackground = true, Name = "Soundtrack" };
        thread.Start();
    }

    /// <summary>Decodes the file and keeps about half a second of sound queued at the output until the track ends.</summary>
    private void PlaybackLoop(Func<IPcmSource> open, int generation, CancellationToken ct)
    {
        IPcmSource? source = null;
        IAudioOutput? output = null;
        try
        {
            try { source = open(); }
            catch (Exception ex) { Post(() => FailIf(generation, ex.Message)); return; }

            output = _makeOutput();
            if (!output.Open(source.SampleRate, source.Channels, out string? problem))
            {
                Post(() => FailIf(generation, problem ?? "No sound device is available."));
                return;
            }
            output.Volume = Volume;

            int perSecond = source.SampleRate * source.Channels;
            Interlocked.Exchange(ref _durationTicks, source.Duration.Ticks);
            Post(() => Started(generation));

            float[] buffer = new float[4096 * source.Channels];
            int highWater = perSecond / 2;
            bool deviceIsPaused = false;
            bool finished = false;
            while (!ct.IsCancellationRequested)
            {
                if (_paused != deviceIsPaused)
                {
                    if (_paused) output.Pause(); else output.Resume();
                    deviceIsPaused = _paused;
                }
                if (_paused) { Thread.Sleep(30); continue; }

                int queued = output.QueuedSamples;
                if (!finished && queued < highWater)
                {
                    int n = source.Read(buffer, 0, buffer.Length);
                    if (n == 0) finished = true; else output.Write(buffer.AsSpan(0, n));
                }
                else if (finished && queued == 0)
                {
                    Thread.Sleep(250);   // let the last of it come out of the speakers
                    if (!ct.IsCancellationRequested) Post(() => Ended(generation));
                    return;
                }
                else Thread.Sleep(15);

                TimeSpan heard = source.Position - TimeSpan.FromSeconds((double)queued / perSecond);
                Interlocked.Exchange(ref _positionTicks, Math.Max(0, heard.Ticks));
            }
        }
        catch (Exception ex)
        {
            // Stopping cancels the download a streaming track is reading from, which surfaces here: that is not an error.
            // Nothing may escape this thread: an unhandled exception would close the whole app.
            if (!ct.IsCancellationRequested && ex is not OperationCanceledException)
                Post(() => FailIf(generation, "This audio file couldn't be played: " + ex.Message));
        }
        finally
        {
            output?.Dispose();
            source?.Dispose();
        }
    }

    private static void Post(Action action) => Dispatcher.UIThread.Post(action);

    private void Started(int generation)
    {
        if (generation != _generation || State == SoundtrackState.Stopped) return;
        Duration = TimeSpan.FromTicks(Interlocked.Read(ref _durationTicks));
        if (State == SoundtrackState.Loading) State = SoundtrackState.Playing;
        Raise();
    }

    private void Ended(int generation)
    {
        if (generation != _generation || State == SoundtrackState.Stopped) return;
        if (TrackIndex + 1 < _tracks.Count) Open(TrackIndex + 1);
        else Stop();
    }

    private void FailIf(int generation, string message)
    {
        if (generation == _generation) Fail(message);
    }

    private void Fail(string message)
    {
        _generation++;
        _cts?.Cancel();
        _cts = null;
        _tick.Stop();
        Error = message;
        State = SoundtrackState.Stopped;
        Source = "";
        Raise();
    }

    private void Refresh()
    {
        if (State is SoundtrackState.Playing or SoundtrackState.Paused)
        {
            Position = TimeSpan.FromTicks(Interlocked.Read(ref _positionTicks));
            Raise();
        }
    }

    private void Raise() => Changed?.Invoke();

    public void Dispose()
    {
        _tick.Stop();
        _cts?.Cancel();
    }
}
