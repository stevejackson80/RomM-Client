namespace RommFrontend.Core.Emulators;

/// <summary>
/// The settings offered as switches and lists, per emulator. Each one is something the emulator really accepts on its command
/// line (checked against its own source or the config file it writes), so choosing it changes what the emulator does and
/// nothing is guessed. Emulators with nothing worth offering here (their settings live only in files) have no entries and
/// keep the free-text arguments.
/// </summary>
public static class EmulatorOptionCatalog
{
    private static OptionChoice C(string value, string label, string arguments, bool windowsOnly = false) => new(value, label, arguments, windowsOnly);

    /// <summary>Dolphin sets any of its configuration values with -C System.Section.Key=Value (the graphics system is called "Graphics", the main one "Dolphin").</summary>
    private static string Dol(string key, string value) => $"-C {key}={value}";

    public static readonly IReadOnlyList<EmulatorOption> Dolphin =
    [
        new("resolution", "Internal resolution", "How sharp the game is drawn: higher is sharper but needs a faster graphics card.",
        [
            C("auto", "Auto (to fit the window)", Dol("Graphics.Settings.InternalResolution", "0")),
            C("1x", "1x (native)", Dol("Graphics.Settings.InternalResolution", "1")),
            C("2x", "2x", Dol("Graphics.Settings.InternalResolution", "2")),
            C("3x", "3x", Dol("Graphics.Settings.InternalResolution", "3")),
            C("4x", "4x", Dol("Graphics.Settings.InternalResolution", "4")),
            C("6x", "6x", Dol("Graphics.Settings.InternalResolution", "6")),
        ]),
        new("aspect", "Aspect ratio", "The shape of the picture.",
        [
            C("auto", "Auto", Dol("Graphics.Settings.AspectRatio", "0")),
            C("16-9", "Force 16:9", Dol("Graphics.Settings.AspectRatio", "1")),
            C("4-3", "Force 4:3", Dol("Graphics.Settings.AspectRatio", "2")),
            C("stretch", "Stretch to the window", Dol("Graphics.Settings.AspectRatio", "3")),
        ]),
        EmulatorOption.Switch("widescreen", "Widescreen hack", "Draws a 4:3 game in true widescreen instead of stretching it. A few games look wrong with it.",
            Dol("Graphics.Settings.wideScreenHack", "True"), Dol("Graphics.Settings.wideScreenHack", "False")),
        new("anisotropic", "Anisotropic filtering", "Keeps textures sharp at steep angles.",
        [
            C("1x", "1x (off)", Dol("Graphics.Enhancements.MaxAnisotropy", "0")),
            C("2x", "2x", Dol("Graphics.Enhancements.MaxAnisotropy", "1")),
            C("4x", "4x", Dol("Graphics.Enhancements.MaxAnisotropy", "2")),
            C("8x", "8x", Dol("Graphics.Enhancements.MaxAnisotropy", "3")),
            C("16x", "16x", Dol("Graphics.Enhancements.MaxAnisotropy", "4")),
        ]),
        new("shaders", "Shader compilation", "How Dolphin builds the graphics shaders. Ubershaders avoid the stutter when something new appears on screen.",
        [
            C("specialized", "Specialized (default)", Dol("Graphics.Settings.ShaderCompilationMode", "0")),
            C("exclusive", "Exclusive ubershaders", Dol("Graphics.Settings.ShaderCompilationMode", "1")),
            C("hybrid", "Hybrid ubershaders (no stutter)", Dol("Graphics.Settings.ShaderCompilationMode", "2")),
            C("skip", "Skip drawing until ready", Dol("Graphics.Settings.ShaderCompilationMode", "3")),
        ]),
        EmulatorOption.Switch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.",
            Dol("Graphics.Hardware.VSync", "True"), Dol("Graphics.Hardware.VSync", "False")),
        EmulatorOption.Switch("dualcore", "Dual core", "Uses a second processor core: faster, but a few games become unstable.",
            Dol("Dolphin.Core.CPUThread", "True"), Dol("Dolphin.Core.CPUThread", "False")),
        new("overclock", "Emulated CPU speed", "Runs the game's processor faster than the real console. It can remove slowdown, but can also upset a game's timing.",
        [
            C("100", "100% (as the console)", Dol("Dolphin.Core.OverclockEnable", "False")),
            C("150", "150%", Dol("Dolphin.Core.OverclockEnable", "True") + " " + Dol("Dolphin.Core.Overclock", "1.5")),
            C("200", "200%", Dol("Dolphin.Core.OverclockEnable", "True") + " " + Dol("Dolphin.Core.Overclock", "2.0")),
            C("300", "300%", Dol("Dolphin.Core.OverclockEnable", "True") + " " + Dol("Dolphin.Core.Overclock", "3.0")),
        ]),
        new("backend", "Graphics backend", "Which graphics system Dolphin draws with. Try another if a game has graphical problems.",
        [
            C("vulkan", "Vulkan", Dol("Dolphin.Core.GFXBackend", "Vulkan")),
            C("opengl", "OpenGL", Dol("Dolphin.Core.GFXBackend", "OGL")),
            C("d3d12", "Direct3D 12", Dol("Dolphin.Core.GFXBackend", "D3D12"), windowsOnly: true),
            C("d3d11", "Direct3D 11", Dol("Dolphin.Core.GFXBackend", "D3D"), windowsOnly: true),
        ]),
        EmulatorOption.Switch("fps", "Show frame rate", "Shows the frames per second on screen.",
            Dol("Graphics.Settings.ShowFPS", "True"), Dol("Graphics.Settings.ShowFPS", "False")),
    ];

    /// <summary>Xenia takes every one of its settings as --name=value; these are the ones its own config file documents.</summary>
    public static readonly IReadOnlyList<EmulatorOption> Xenia =
    [
        new("resolution", "Render resolution", "Draws the game at a multiple of its normal resolution: sharper, but needs a faster graphics card.",
        [
            C("1x", "1x (native)", "--draw_resolution_scale_x=1 --draw_resolution_scale_y=1"),
            C("2x", "2x", "--draw_resolution_scale_x=2 --draw_resolution_scale_y=2"),
            C("3x", "3x", "--draw_resolution_scale_x=3 --draw_resolution_scale_y=3"),
        ]),
        new("display", "Display resolution", "For games that can render in more than one resolution. Not every game follows it.",
        [
            C("480", "640 x 480", "--internal_display_resolution=0"),
            C("720", "1280 x 720 (default)", "--internal_display_resolution=8"),
            C("1080", "1920 x 1080", "--internal_display_resolution=16"),
        ]),
        new("antialiasing", "Anti-aliasing", "Smooths jagged edges after the picture is drawn.",
        [
            C("none", "Off", "--postprocess_antialiasing=none"),
            C("fxaa", "FXAA", "--postprocess_antialiasing=fxaa"),
            C("fxaa-extreme", "FXAA (extreme)", "--postprocess_antialiasing=fxaa_extreme"),
        ]),
        new("scaling", "Scaling and sharpening", "How the picture is stretched to the screen.",
        [
            C("bilinear", "Plain stretch", "--postprocess_scaling_and_sharpening=bilinear"),
            C("cas", "AMD contrast adaptive sharpening", "--postprocess_scaling_and_sharpening=cas"),
            C("fsr", "AMD FidelityFX Super Resolution", "--postprocess_scaling_and_sharpening=fsr"),
        ]),
        EmulatorOption.Switch("vsync", "Wait for vertical sync", "Stops the picture tearing.", "--vsync=true", "--vsync=false"),
        new("framerate", "Frame rate limit", "The most frames per second Xenia will draw.",
        [
            C("30", "30", "--framerate_limit=30"),
            C("60", "60", "--framerate_limit=60"),
            C("unlimited", "Unlimited", "--framerate_limit=0"),
        ]),
        EmulatorOption.Switch("teamninja", "Fix missing characters (Team Ninja games)", "Fixes games from Team Ninja (such as Ninja Gaiden) whose character models do not appear.",
            "--clear_memory_page_state=true", "--clear_memory_page_state=false"),
        new("language", "Game language", "The language the game is started in, for games that offer it.",
        [
            C("en", "English", "--user_language=1"),
            C("ja", "Japanese", "--user_language=2"),
            C("de", "German", "--user_language=3"),
            C("fr", "French", "--user_language=4"),
            C("es", "Spanish", "--user_language=5"),
            C("it", "Italian", "--user_language=6"),
            C("ko", "Korean", "--user_language=7"),
            C("pt", "Portuguese", "--user_language=9"),
            C("pl", "Polish", "--user_language=11"),
            C("ru", "Russian", "--user_language=12"),
            C("nl", "Dutch", "--user_language=16"),
        ]),
    ];

    public static readonly IReadOnlyList<EmulatorOption> Pcsx2 =
    [
        EmulatorOption.Switch("fastboot", "Fast boot", "Skips the PlayStation 2 start-up screen and goes straight to the game. Off shows it, which a few games need.", "-fastboot", "-slowboot"),
    ];

    public static readonly IReadOnlyList<EmulatorOption> DuckStation =
    [
        EmulatorOption.Switch("fastboot", "Fast boot", "Skips the PlayStation start-up screen and goes straight to the game. Off shows it, which a few games need.", "-fastboot", "-slowboot"),
    ];

    public static readonly IReadOnlyList<EmulatorOption> RetroArch =
    [
        EmulatorOption.Switch("verbose", "Detailed log", "Writes a more detailed log, for tracking down a problem.", "--verbose", ""),
    ];
}
