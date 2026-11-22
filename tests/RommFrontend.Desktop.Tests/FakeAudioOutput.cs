namespace RommFrontend.Desktop.Tests;

/// <summary>Stands in for the sound device: counts what is played and lets time drain the queue like a real speaker would.</summary>
internal sealed class FakeAudioOutput : RommFrontend.Desktop.Input.IAudioOutput
{
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private long _written;
    private int _rate = 1, _channels = 1;
    private bool _paused;
    private long _playedBeforePause;

    public bool Opened { get; private set; }
    public int Rate => _rate;
    public int Channels => _channels;
    public long Written => Interlocked.Read(ref _written);
    public float LastVolume { get; private set; }

    public bool Open(int sampleRate, int channels, out string? error)
    {
        _rate = sampleRate; _channels = channels; Opened = true; error = null;
        _clock.Start();
        return true;
    }

    private long Played => Math.Min(Written, _playedBeforePause + (_paused ? 0 : (long)(_clock.Elapsed.TotalSeconds * _rate * _channels)));

    public void Write(ReadOnlySpan<float> samples) => Interlocked.Add(ref _written, samples.Length);

    public int QueuedSamples => (int)Math.Max(0, Written - Played);

    public void Pause() { _playedBeforePause = Played; _paused = true; _clock.Restart(); }

    public void Resume() { _paused = false; _clock.Restart(); }

    public void Clear() { }

    public float Volume { set => LastVolume = value; }

    public void Dispose() { }
}
