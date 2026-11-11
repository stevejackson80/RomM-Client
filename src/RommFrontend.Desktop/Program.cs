using Avalonia;
using RommFrontend.Desktop.Input;

namespace RommFrontend.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // "RommFrontend --controllers" lists the controllers the app can see, then exits (a quick way to check support).
        if (args.Contains("--controllers")) return ListControllers();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    private static int ListControllers()
    {
        if (!Sdl.TryInit())
        {
            Console.WriteLine("Controller support is not available: the SDL3 library could not be loaded.");
            return 1;
        }
        Sdl.Update();
        var ids = Sdl.Gamepads();
        Console.WriteLine($"SDL3 loaded. {ids.Count} controller(s) connected.");
        foreach (var id in ids)
        {
            var pad = Sdl.Open(id);
            if (pad == 0) continue;
            Console.WriteLine($"  {Sdl.Name(pad)} ({(Sdl.IsPlayStation(Sdl.Type(pad)) ? "PlayStation" : "Xbox-style")} buttons)");
            Sdl.Close(pad);
        }
        Sdl.Quit();
        return 0;
    }
}
