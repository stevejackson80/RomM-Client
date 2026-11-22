using Avalonia;
using RommFrontend.Desktop.Input;

namespace RommFrontend.Desktop;

/// <summary>Starts the app.</summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // "RommFrontend --controllers" lists the controllers the app can see, then exits (a quick way to check support).
        if (args.Contains("--controllers")) return ListControllers();

        // "RommFrontend --audio" opens the sound device and plays a moment of silence (a quick way to check sound support).
        if (args.Contains("--audio")) return CheckAudio();

        // "RommFrontend --sdl-guids" lists the controllers with XInput off, as Cemu's SDL sees them (run by the app itself, see CemuGuidProbe).
        if (args.Contains("--sdl-guids")) return CemuGuidProbe.Print();
        RommFrontend.Core.Emulators.CemuControls.GuidsSeenByCemu = CemuGuidProbe.Guids;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    private static int CheckAudio()
    {
        using (SdlAudioOutput output = new())
        {
            if (!output.Open(44100, 2, out string? problem))
            {
                Console.WriteLine("Sound is not available: " + problem);
                return 1;
            }
            output.Write(new float[44100 / 5 * 2]);
            Console.WriteLine("Sound device opened.");
            return 0;
        }
    }

    private static int ListControllers()
    {
        if (!Sdl.TryInit())
        {
            Console.WriteLine("Controller support is not available: the SDL3 library could not be loaded.");
            return 1;
        }
        Sdl.Update();
        List<uint> ids = Sdl.Gamepads();
        Console.WriteLine($"SDL3 loaded. {ids.Count} controller(s) connected.");
        foreach (uint id in ids)
        {
            nint pad = Sdl.Open(id);
            if (pad == 0) continue;
            Console.WriteLine($"  {Sdl.Name(pad)} ({(Sdl.IsPlayStation(Sdl.Type(pad)) ? "PlayStation" : "Xbox-style")} buttons)");
            Sdl.Close(pad);
        }
        Sdl.Quit();
        return 0;
    }
}
