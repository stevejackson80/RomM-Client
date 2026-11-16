using System.Reflection;
using System.Runtime.InteropServices;

namespace RommFrontend.Desktop.Input;

/// <summary>
/// The few SDL3 functions needed to read game controllers (SDL maps Xbox, PlayStation, Switch and generic pads to one
/// layout and works the same on Windows and Linux). Calls are plain function pointers, so they work when compiled ahead of time.
/// If the SDL library can't be loaded, <see cref="TryInit"/> says so and the app simply has no controller input.
/// </summary>
internal static partial class Sdl
{
    private const string Lib = "SDL3";

    public const uint InitGamepad = 0x00002000;

    // SDL_GamepadButton
    public const int ButtonSouth = 0, ButtonEast = 1, ButtonWest = 2, ButtonNorth = 3, ButtonBack = 4, ButtonStart = 6,
        ButtonLeftShoulder = 9, ButtonRightShoulder = 10, ButtonDpadUp = 11, ButtonDpadDown = 12, ButtonDpadLeft = 13, ButtonDpadRight = 14;

    // SDL_GamepadAxis
    public const int AxisLeftX = 0, AxisLeftY = 1, AxisRightX = 2, AxisRightY = 3, AxisLeftTrigger = 4, AxisRightTrigger = 5;

    // SDL_GamepadType: the PlayStation family (PS3, PS4, PS5)
    public static bool IsPlayStation(int type) => type is 4 or 5 or 6;

    // SDL_GamepadType: Xbox 360 and Xbox One style pads
    public static bool IsXbox(int type) => type is 2 or 3;

    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool SDL_Init(uint flags);
    [LibraryImport(Lib)] private static partial void SDL_QuitSubSystem(uint flags);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SDL_SetHint(string name, string value);
    [LibraryImport(Lib)] private static partial nint SDL_GetGamepads(out int count);
    [LibraryImport(Lib)] private static partial void SDL_free(nint memory);
    [LibraryImport(Lib)] private static partial nint SDL_OpenGamepad(uint id);
    [LibraryImport(Lib)] private static partial void SDL_CloseGamepad(nint gamepad);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool SDL_GamepadConnected(nint gamepad);
    [LibraryImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool SDL_GetGamepadButton(nint gamepad, int button);
    [LibraryImport(Lib)] private static partial short SDL_GetGamepadAxis(nint gamepad, int axis);
    [LibraryImport(Lib)] private static partial int SDL_GetGamepadType(nint gamepad);
    [LibraryImport(Lib)] private static partial void SDL_UpdateGamepads();
    [LibraryImport(Lib)] private static partial nint SDL_GetGamepadName(nint gamepad);
    [LibraryImport(Lib)] private static partial nint SDL_GetGamepadJoystick(nint gamepad);
    [LibraryImport(Lib)] private static partial uint SDL_GetGamepadID(nint gamepad);
    [LibraryImport(Lib)] private static partial nint SDL_GetJoysticks(out int count);
    [LibraryImport(Lib)] private static partial SdlGuid SDL_GetJoystickGUID(nint joystick);
    [LibraryImport(Lib)] private static partial nint SDL_GetGamepadMapping(nint gamepad);
    [LibraryImport(Lib)] private static partial ushort SDL_GetGamepadVendor(nint gamepad);
    [LibraryImport(Lib)] private static partial ushort SDL_GetGamepadProduct(nint gamepad);

    private static bool _resolverSet;

    private static void EnsureResolver()
    {
        if (_resolverSet) return;
        _resolverSet = true;
        NativeLibrary.SetDllImportResolver(typeof(Sdl).Assembly, Resolve);
    }

    /// <summary>Loads SDL and starts its controller support. False if SDL isn't available on this system.</summary>
    public static bool TryInit()
    {
        try
        {
            EnsureResolver();
            // Controllers keep working while a game has the screen (the quit chord is watched then).
            SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
            return SDL_Init(InitGamepad);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != Lib) return 0;
        // The copy shipped beside the app first, then whatever the system has installed.
        string[] candidates = OperatingSystem.IsWindows() ? ["SDL3.dll"]
            : OperatingSystem.IsMacOS() ? ["libSDL3.dylib", "libSDL3.0.dylib"]
            : ["libSDL3.so", "libSDL3.so.0"];
        foreach (var candidate in candidates)
        {
            if (NativeLibrary.TryLoad(Path.Combine(AppContext.BaseDirectory, candidate), out var handle)) return handle;
            if (NativeLibrary.TryLoad(candidate, assembly, path, out handle)) return handle;
        }
        return 0;
    }

    /// <summary>Starts SDL's audio support (separate from controllers). False if SDL isn't available.</summary>
    public static bool TryInitAudio(out string? problem)
    {
        try
        {
            EnsureResolver();
            if (SdlAudioNative.SDL_InitSubSystem(SdlAudioNative.InitAudio)) { problem = null; return true; }
            problem = "No sound device is available.";   // SDL loaded, but found nothing to play through
            return false;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            problem = "Sound isn't available: the SDL3 library could not be loaded.";
            return false;
        }
    }

    /// <summary>
    /// Lets go of the controller support only. (SDL_Quit would shut down every part of SDL, including the sound the app may still
    /// have open: destroying a sound stream after that corrupted memory and crashed the app when a window closed while music played.)
    /// </summary>
    public static void Quit() => SDL_QuitSubSystem(InitGamepad);

    public static void Update() => SDL_UpdateGamepads();

    /// <summary>The ids of the connected controllers.</summary>
    public static List<uint> Gamepads()
    {
        var ids = new List<uint>();
        var list = SDL_GetGamepads(out var count);
        if (list == 0) return ids;
        try
        {
            for (var i = 0; i < count; i++) ids.Add((uint)Marshal.ReadInt32(list, i * sizeof(uint)));
        }
        finally { SDL_free(list); }
        return ids;
    }

    public static nint Open(uint id) => SDL_OpenGamepad(id);

    public static void Close(nint gamepad) => SDL_CloseGamepad(gamepad);

    public static bool Connected(nint gamepad) => SDL_GamepadConnected(gamepad);

    public static bool Button(nint gamepad, int button) => SDL_GetGamepadButton(gamepad, button);

    public static short Axis(nint gamepad, int axis) => SDL_GetGamepadAxis(gamepad, axis);

    public static int Type(nint gamepad) => SDL_GetGamepadType(gamepad);

    public static int Vendor(nint gamepad) => SDL_GetGamepadVendor(gamepad);

    public static int Product(nint gamepad) => SDL_GetGamepadProduct(gamepad);

    /// <summary>The pad's GUID as emulators write it (32 hex digits), or "" if SDL has none.</summary>
    public static string Guid(nint gamepad) => SDL_GetGamepadJoystick(gamepad) is var joystick and not 0 ? SDL_GetJoystickGUID(joystick).Text() : "";

    /// <summary>
    /// The pad's place in the list of every joystick (flight sticks and virtual joysticks too), which is how an emulator that reads
    /// joysticks by number (melonDS) is told which one to use; -1 if it is not in the list.
    /// </summary>
    public static int JoystickIndex(nint gamepad)
    {
        var id = SDL_GetGamepadID(gamepad);
        var list = SDL_GetJoysticks(out var count);
        if (list == 0) return -1;
        try
        {
            for (var i = 0; i < count; i++) if ((uint)Marshal.ReadInt32(list, i * sizeof(uint)) == id) return i;
            return -1;
        }
        finally { SDL_free(list); }
    }

    /// <summary>The mapping SDL uses to turn this pad's raw buttons into gamepad ones, as one line ("guid,name,a:b0,...").</summary>
    public static string Mapping(nint gamepad)
    {
        var text = SDL_GetGamepadMapping(gamepad);
        if (text == 0) return "";
        try { return Marshal.PtrToStringUTF8(text) ?? ""; } finally { SDL_free(text); }
    }

    public static string Name(nint gamepad) => Marshal.PtrToStringUTF8(SDL_GetGamepadName(gamepad)) ?? "Controller";
}

/// <summary>SDL's 16-byte controller GUID.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
internal unsafe struct SdlGuid
{
    public fixed byte Data[16];

    /// <summary>The 32 lower-case hex digits SDL writes a GUID as (and emulators store it as).</summary>
    public readonly string Text()
    {
        var chars = new char[32];
        fixed (byte* d = Data)
            for (var i = 0; i < 16; i++) { chars[i * 2] = "0123456789abcdef"[d[i] >> 4]; chars[i * 2 + 1] = "0123456789abcdef"[d[i] & 15]; }
        return new string(chars);
    }
}
