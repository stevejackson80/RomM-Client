using System.Runtime.InteropServices;

namespace RommFrontend.Desktop.Input;

/// <summary>SDL3's audio stream functions: push decoded samples at a device and ask how many are still waiting to be played.</summary>
internal static partial class SdlAudioNative
{
    private const string Lib = "SDL3";

    public const uint InitAudio = 0x00000010;
    public const uint DefaultPlaybackDevice = 0xFFFFFFFF;
    public const int FormatF32 = 0x8120;   // 32-bit float, little endian

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioSpec
    {
        public int Format;
        public int Channels;
        public int Freq;
    }

    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool SDL_InitSubSystem(uint flags);
    [LibraryImport(Lib)] public static partial nint SDL_OpenAudioDeviceStream(uint device, in AudioSpec spec, nint callback, nint userdata);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool SDL_ResumeAudioStreamDevice(nint stream);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool SDL_PauseAudioStreamDevice(nint stream);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool SDL_PutAudioStreamData(nint stream, nint data, int length);
    [LibraryImport(Lib)] public static partial int SDL_GetAudioStreamQueued(nint stream);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool SDL_ClearAudioStream(nint stream);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool SDL_SetAudioStreamGain(nint stream, float gain);
    [LibraryImport(Lib)] public static partial void SDL_DestroyAudioStream(nint stream);
    [LibraryImport(Lib)] public static partial void SDL_QuitSubSystem(uint flags);
}

/// <summary>Somewhere decoded sound can be sent to be heard. The real one uses SDL3; tests use a stand-in.</summary>
internal interface IAudioOutput : IDisposable
{
    /// <summary>Opens the default sound device for this format. False (with a reason) if there is no usable device.</summary>
    bool Open(int sampleRate, int channels, out string? error);

    void Write(ReadOnlySpan<float> samples);

    /// <summary>How many samples (frames x channels) have been written but not yet played.</summary>
    int QueuedSamples { get; }

    void Pause();
    void Resume();

    /// <summary>Drops everything waiting to be played.</summary>
    void Clear();

    float Volume { set; }
}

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
