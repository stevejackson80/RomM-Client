using RommFrontend.Core;
using System.Windows.Media;
using System.Windows.Threading;
using RommFrontend.Core.Api;
using RommFrontend.Core.Audio;
using RommFrontend.Core.Library;

namespace RommFrontend.App.Services;

public enum SoundtrackState { Stopped, Loading, Playing, Paused }

/// <summary>
/// Plays a game's soundtrack (the audio files RomM stores beside the game) on this PC.
///
/// It streams straight from the server through <see cref="LocalStreamProxy"/>, so nothing is downloaded and seeking
/// works. If a track is already cached it plays from disk (works offline). If streaming fails, that one track is
/// downloaded into the cache and played from there. Multi-track soundtracks play one after another.
/// </summary>
public sealed class SoundtrackPlayer : IDisposable
{
    private readonly AppServices _svc;
    private readonly MediaPlayer _player = new() { Volume = 0.85 };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    // Windows' media engine doesn't always report a stream that can't be opened, so don't wait forever.
    private readonly DispatcherTimer _openTimeout = new() { Interval = TimeSpan.FromSeconds(12) };
    private LocalStreamProxy? _proxy;
    private IReadOnlyList<RommRomFile> _tracks = [];
    private int _generation;     // bumped on every open/stop so late events from an old track are ignored
    private bool _streamingThisTrack;

    public SoundtrackPlayer(AppServices svc)
    {
        _svc = svc;
        _player.MediaOpened += (_, _) => OnOpened();
        _player.MediaEnded += (_, _) => OnEnded();
        _player.MediaFailed += (_, e) => OnFailed(e.ErrorException?.Message);
        _tick.Tick += (_, _) => Refresh();
        _openTimeout.Tick += (_, _) =>
        {
            _openTimeout.Stop();
            if (State == SoundtrackState.Loading) OnFailed("Timed out waiting for the audio to start.");
        };
    }

    public RommRom? Rom { get; private set; }
    public RommRomFile? Track { get; private set; }
    public int TrackIndex { get; private set; }
    public int TrackCount => _tracks.Count;
    public SoundtrackState State { get; private set; } = SoundtrackState.Stopped;
    public TimeSpan Position { get; private set; }
    public TimeSpan Duration { get; private set; }
    /// <summary>How the current track is being delivered: "Streaming" or "From cache". Empty when stopped.</summary>
    public string Source { get; private set; } = "";
    public string? Error { get; private set; }

    public event Action? Changed;

    public bool IsActive => State != SoundtrackState.Stopped;
    public bool IsFor(RommRom rom) => IsActive && Rom?.Id == rom.Id;

    /// <summary>Starts the soundtrack from its first track (replacing anything already playing).</summary>
    public void Play(RommRom rom)
    {
        var tracks = RomFiles.Soundtrack(rom);
        if (tracks.Count == 0) return;
        Stop();
        Rom = rom;
        _tracks = tracks;
        Error = null;
        Open(0);
    }

    public void TogglePause()
    {
        switch (State)
        {
            case SoundtrackState.Playing: _player.Pause(); State = SoundtrackState.Paused; break;
            case SoundtrackState.Paused: _player.Play(); State = SoundtrackState.Playing; break;
            default: return;
        }
        Raise();
    }

    public void Stop()
    {
        _generation++;
        _openTimeout.Stop();
        _tick.Stop();
        _player.Stop();
        _player.Close();
        State = SoundtrackState.Stopped;
        Source = "";
        Position = Duration = TimeSpan.Zero;
        Raise();
    }

    // ------------------------------------------------------------------ track handling

    private void Open(int index)
    {
        _generation++;
        TrackIndex = index;
        Track = _tracks[index];
        Position = Duration = TimeSpan.Zero;
        State = SoundtrackState.Loading;

        var cached = _svc.Cache.AudioPath(Rom!, Track);
        if (_svc.Cache.IsAudioCached(Rom!, Track))
        {
            _streamingThisTrack = false;
            Source = "From cache";
            StartPlayer(new Uri(cached));
        }
        else if (_svc.Client is null)
        {
            Fail("Not connected to the server, and this soundtrack isn't saved for offline play.");
        }
        else
        {
            _streamingThisTrack = true;
            Source = "Streaming";
            try
            {
                _proxy ??= new LocalStreamProxy(() => _svc.Client);
                StartPlayer(_proxy.Register(_svc.Cache.AudioServerPath(Rom!, Track), Track.FileName));
            }
            catch (Exception ex) { Fail(ex.Message); }
        }
        Raise();
    }

    private void StartPlayer(Uri uri)
    {
        _player.Open(uri);
        _player.Play();
        _tick.Start();
        _openTimeout.Stop();
        _openTimeout.Start();
    }

    private void OnOpened()
    {
        if (State == SoundtrackState.Stopped) return;
        _openTimeout.Stop();
        Duration = _player.NaturalDuration.HasTimeSpan ? _player.NaturalDuration.TimeSpan : TimeSpan.Zero;
        if (State == SoundtrackState.Loading) State = SoundtrackState.Playing;
        Raise();
    }

    private void OnEnded()
    {
        if (State == SoundtrackState.Stopped) return;
        if (TrackIndex + 1 < _tracks.Count) Open(TrackIndex + 1);
        else Stop();
    }

    /// <summary>Streaming failed (format, proxy or network): cache this one track and play it from disk.</summary>
    private void OnFailed(string? reason)
    {
        if (State == SoundtrackState.Stopped) return;
        if (_streamingThisTrack && Rom != null && Track != null) { _ = CacheThenPlayAsync(_generation, Rom, Track); return; }
        Fail(reason ?? "This audio file couldn't be played.");
    }

    private async Task CacheThenPlayAsync(int generation, RommRom rom, RommRomFile track)
    {
        _streamingThisTrack = false;
        Source = "Downloading to cache";
        State = SoundtrackState.Loading;
        Raise();
        try
        {
            var path = await _svc.Cache.EnsureAudioAsync(rom, track, null, CancellationToken.None);
            if (generation != _generation) return; // the player moved on while we were downloading
            Source = "From cache";
            StartPlayer(new Uri(path));
            Raise();
        }
        catch (Exception ex) when (generation == _generation)
        {
            Fail(ex.Message);
        }
    }

    private void Fail(string message)
    {
        _generation++;
        _tick.Stop();
        _openTimeout.Stop();
        Error = message;
        State = SoundtrackState.Stopped;
        Source = "";
        Raise();
    }

    private void Refresh()
    {
        if (State is SoundtrackState.Playing or SoundtrackState.Paused)
        {
            Position = _player.Position;
            Raise();
        }
    }

    private void Raise() => Changed?.Invoke();

    public void Dispose()
    {
        _tick.Stop();
        _openTimeout.Stop();
        _player.Close();
        _proxy?.Dispose();
    }
}
