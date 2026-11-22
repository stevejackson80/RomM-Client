using System.Runtime.InteropServices;

namespace RommFrontend.Desktop.Input;

/// <summary>SDL3's audio stream functions: push decoded samples at a device and ask how many are still waiting to be played.</summary>
internal static partial class SdlAudioNative
{
    private const string Lib = "SDL3";

    public const uint InitAudio = 0x00000010;
    public const uint DefaultPlaybackDevice = 0xFFFFFFFF;
    public const int FormatF32 = 0x8120;   // 32-bit float, little endian

    /// <summary>SDL's description of an audio stream's format.</summary>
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
