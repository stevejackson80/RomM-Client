namespace RommFrontend.Desktop.Input;

/// <summary>Plays samples through an SDL audio stream.</summary>
internal sealed class SdlAudioOutput : IAudioOutput
{
    private nint _stream;
    private bool _audioStarted;

    public bool Open(int sampleRate, int channels, out string? error)
    {
        try
        {
            if (!Sdl.TryInitAudio(out string? problem)) { error = problem; return false; }
            _audioStarted = true;
            SdlAudioNative.AudioSpec spec = new() { Format = SdlAudioNative.FormatF32, Channels = channels, Freq = sampleRate };
            _stream = SdlAudioNative.SDL_OpenAudioDeviceStream(SdlAudioNative.DefaultPlaybackDevice, in spec, 0, 0);
            if (_stream == 0) { error = "No sound device is available."; return false; }
            SdlAudioNative.SDL_ResumeAudioStreamDevice(_stream);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            error = "Sound isn't available: the SDL3 library could not be loaded.";
            return false;
        }
    }

    public unsafe void Write(ReadOnlySpan<float> samples)
    {
        if (_stream == 0 || samples.IsEmpty) return;
        fixed (float* p = samples) SdlAudioNative.SDL_PutAudioStreamData(_stream, (nint)p, samples.Length * sizeof(float));
    }

    public int QueuedSamples => _stream == 0 ? 0 : SdlAudioNative.SDL_GetAudioStreamQueued(_stream) / sizeof(float);

    public void Pause() { if (_stream != 0) SdlAudioNative.SDL_PauseAudioStreamDevice(_stream); }

    public void Resume() { if (_stream != 0) SdlAudioNative.SDL_ResumeAudioStreamDevice(_stream); }

    public void Clear() { if (_stream != 0) SdlAudioNative.SDL_ClearAudioStream(_stream); }

    public float Volume { set { if (_stream != 0) SdlAudioNative.SDL_SetAudioStreamGain(_stream, value); } }

    public void Dispose()
    {
        if (_stream == 0) return;
        SdlAudioNative.SDL_DestroyAudioStream(_stream);   // also closes the device it opened
        _stream = 0;
        if (_audioStarted) { SdlAudioNative.SDL_QuitSubSystem(SdlAudioNative.InitAudio); _audioStarted = false; }   // undoes this output's init
    }
}
