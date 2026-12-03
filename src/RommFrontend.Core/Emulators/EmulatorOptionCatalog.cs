namespace RommFrontend.Core.Emulators;

/// <summary>
/// The settings offered as switches and lists, per emulator. Each one is either something the emulator really accepts on its
/// command line or a value in its settings file, checked against its own source or a settings file it wrote, so choosing it
/// changes what the emulator does and nothing is guessed. Wherever the emulator's own default is known it is recorded, so the
/// player can see what "default" means. Emulators with nothing worth offering here keep the free-text arguments.
/// </summary>
public static class EmulatorOptionCatalog
{
    private static OptionChoice C(string value, string label, string arguments, bool windowsOnly = false) => new(value, label, arguments, windowsOnly);

    /// <summary>A choice that writes one value into the emulator's settings file.</summary>
    private static OptionChoice F(string value, string label, string section, string key, string fileValue) =>
        new(value, label, "", Config: [new(section, key, fileValue)]);

    /// <summary>Dolphin sets any of its configuration values with -C System.Section.Key=Value (the graphics system is called "Graphics", the main one "Dolphin").</summary>
    private static string Dol(string key, string value) => $"-C {key}={value}";

    // ------------------------------------------------------------------ command line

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
        ], DefaultValue: "1x"),
        new("aspect", "Aspect ratio", "The shape of the picture.",
        [
            C("auto", "Auto", Dol("Graphics.Settings.AspectRatio", "0")),
            C("16-9", "Force 16:9", Dol("Graphics.Settings.AspectRatio", "1")),
            C("4-3", "Force 4:3", Dol("Graphics.Settings.AspectRatio", "2")),
            C("stretch", "Stretch to the window", Dol("Graphics.Settings.AspectRatio", "3")),
        ], DefaultValue: "auto"),
        EmulatorOption.Switch("widescreen", "Widescreen hack", "Draws a 4:3 game in true widescreen instead of stretching it. A few games look wrong with it.",
            Dol("Graphics.Settings.wideScreenHack", "True"), Dol("Graphics.Settings.wideScreenHack", "False"), defaultValue: "off"),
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
            C("specialized", "Specialized", Dol("Graphics.Settings.ShaderCompilationMode", "0")),
            C("exclusive", "Exclusive ubershaders", Dol("Graphics.Settings.ShaderCompilationMode", "1")),
            C("hybrid", "Hybrid ubershaders (no stutter)", Dol("Graphics.Settings.ShaderCompilationMode", "2")),
            C("skip", "Skip drawing until ready", Dol("Graphics.Settings.ShaderCompilationMode", "3")),
        ], DefaultValue: "specialized"),
        EmulatorOption.Switch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.",
            Dol("Graphics.Hardware.VSync", "True"), Dol("Graphics.Hardware.VSync", "False"), defaultValue: "off"),
        EmulatorOption.Switch("dualcore", "Dual core", "Uses a second processor core: faster, but a few games become unstable.",
            Dol("Dolphin.Core.CPUThread", "True"), Dol("Dolphin.Core.CPUThread", "False"), defaultValue: "off"),
        new("overclock", "Emulated CPU speed", "Runs the game's processor faster than the real console. It can remove slowdown, but can also upset a game's timing.",
        [
            C("100", "100% (as the console)", Dol("Dolphin.Core.OverclockEnable", "False")),
            C("150", "150%", Dol("Dolphin.Core.OverclockEnable", "True") + " " + Dol("Dolphin.Core.Overclock", "1.5")),
            C("200", "200%", Dol("Dolphin.Core.OverclockEnable", "True") + " " + Dol("Dolphin.Core.Overclock", "2.0")),
            C("300", "300%", Dol("Dolphin.Core.OverclockEnable", "True") + " " + Dol("Dolphin.Core.Overclock", "3.0")),
        ], DefaultValue: "100"),
        new("backend", "Graphics backend", "Which graphics system Dolphin draws with. Try another if a game has graphical problems.",
        [
            C("vulkan", "Vulkan", Dol("Dolphin.Core.GFXBackend", "Vulkan")),
            C("opengl", "OpenGL", Dol("Dolphin.Core.GFXBackend", "OGL")),
            C("d3d12", "Direct3D 12", Dol("Dolphin.Core.GFXBackend", "D3D12"), windowsOnly: true),
            C("d3d11", "Direct3D 11", Dol("Dolphin.Core.GFXBackend", "D3D"), windowsOnly: true),
        ]),
        EmulatorOption.Switch("fps", "Show frame rate", "Shows the frames per second on screen.",
            Dol("Graphics.Settings.ShowFPS", "True"), Dol("Graphics.Settings.ShowFPS", "False"), defaultValue: "off"),
    ];

    /// <summary>Xenia takes every one of its settings as --name=value; these are the ones its own config file documents (with the defaults it lists).</summary>
    public static readonly IReadOnlyList<EmulatorOption> Xenia =
    [
        new("resolution", "Render resolution", "Draws the game at a multiple of its normal resolution: sharper, but needs a faster graphics card.",
        [
            C("1x", "1x (native)", "--draw_resolution_scale_x=1 --draw_resolution_scale_y=1"),
            C("2x", "2x", "--draw_resolution_scale_x=2 --draw_resolution_scale_y=2"),
            C("3x", "3x", "--draw_resolution_scale_x=3 --draw_resolution_scale_y=3"),
        ], DefaultValue: "1x"),
        new("display", "Display resolution", "For games that can render in more than one resolution. Not every game follows it.",
        [
            C("480", "640 x 480", "--internal_display_resolution=0"),
            C("720", "1280 x 720", "--internal_display_resolution=8"),
            C("1080", "1920 x 1080", "--internal_display_resolution=16"),
        ], DefaultValue: "720"),
        new("antialiasing", "Anti-aliasing", "Smooths jagged edges after the picture is drawn.",
        [
            C("none", "Off", "--postprocess_antialiasing=none"),
            C("fxaa", "FXAA", "--postprocess_antialiasing=fxaa"),
            C("fxaa-extreme", "FXAA (extreme)", "--postprocess_antialiasing=fxaa_extreme"),
        ], DefaultValue: "none"),
        new("scaling", "Scaling and sharpening", "How the picture is stretched to the screen.",
        [
            C("bilinear", "Plain stretch", "--postprocess_scaling_and_sharpening=bilinear"),
            C("cas", "AMD contrast adaptive sharpening", "--postprocess_scaling_and_sharpening=cas"),
            C("fsr", "AMD FidelityFX Super Resolution", "--postprocess_scaling_and_sharpening=fsr"),
        ], DefaultValue: "bilinear"),
        EmulatorOption.Switch("vsync", "Wait for vertical sync", "Stops the picture tearing.", "--vsync=true", "--vsync=false", defaultValue: "on"),
        new("framerate", "Frame rate limit", "The most frames per second Xenia will draw.",
        [
            C("30", "30", "--framerate_limit=30"),
            C("60", "60", "--framerate_limit=60"),
            C("unlimited", "Unlimited", "--framerate_limit=0"),
        ], DefaultValue: "unlimited"),
        new("hid", "Controller input", "Which controller systems Xenia reads. Automatic reads all of them, which doubles the input (lag, a stick stuck full left or right) when Steam Input or DS4Windows makes a PlayStation pad look like an Xbox pad as well: choose SDL or XInput then.",
        [
            C("sdl", "SDL (PlayStation and most other pads)", "--hid=sdl"),
            C("xinput", "XInput (Xbox pads, or pads that Steam / DS4Windows make look like one)", "--hid=xinput", windowsOnly: true),
            C("any", "Automatic (all of them)", "--hid=any"),
        ], DefaultValue: "any"),
        new("deadzone", "Stick dead zone", "How far a stick must move before the game sees it. A little can stop a worn or noisy stick drifting; too much makes steering feel dull.",
        [
            C("none", "None", "--left_stick_deadzone_percentage=0 --right_stick_deadzone_percentage=0"),
            C("small", "Small (5%)", "--left_stick_deadzone_percentage=0.05 --right_stick_deadzone_percentage=0.05"),
            C("medium", "Medium (10%)", "--left_stick_deadzone_percentage=0.1 --right_stick_deadzone_percentage=0.1"),
            C("large", "Large (20%)", "--left_stick_deadzone_percentage=0.2 --right_stick_deadzone_percentage=0.2"),
        ], DefaultValue: "none"),
        EmulatorOption.Switch("vibration", "Controller vibration", "Shakes the controller when the game asks it to.", "--vibration=true", "--vibration=false", defaultValue: "on"),
        EmulatorOption.Switch("teamninja", "Fix missing characters (Team Ninja games)", "Fixes games from Team Ninja (such as Ninja Gaiden) whose character models do not appear.",
            "--clear_memory_page_state=true", "--clear_memory_page_state=false", defaultValue: "off"),
        new("language", "Game language", "The language the game is started in, for games that offer it. Not available with current Windows builds of Xenia.",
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
        ], DefaultValue: "en"),
    ];

    private static EmulatorOption FastBoot(string system) =>
        EmulatorOption.Switch("fastboot", "Fast boot", $"Skips the {system} start-up screen and goes straight to the game. Off shows it, which a few games need.", "-fastboot", "-slowboot");

    // ------------------------------------------------------------------ settings files

    /// <summary>PCSX2: values in inis/PCSX2.ini ([EmuCore] and [EmuCore/GS]).</summary>
    public static readonly IReadOnlyList<EmulatorOption> Pcsx2 =
    [
        FastBoot("PlayStation 2"),
        new("resolution", "Internal resolution", "How sharp the game is drawn: higher is sharper but needs a faster graphics card.",
        [
            F("1x", "1x (native)", "EmuCore/GS", "upscale_multiplier", "1"),
            F("2x", "2x (about 720p)", "EmuCore/GS", "upscale_multiplier", "2"),
            F("3x", "3x (about 1080p)", "EmuCore/GS", "upscale_multiplier", "3"),
            F("4x", "4x (about 1440p)", "EmuCore/GS", "upscale_multiplier", "4"),
            F("6x", "6x (about 4K)", "EmuCore/GS", "upscale_multiplier", "6"),
        ], DefaultValue: "1x"),
        new("aspect", "Aspect ratio", "The shape of the picture.",
        [
            F("stretch", "Stretch to the window", "EmuCore/GS", "AspectRatio", "Stretch"),
            F("auto", "Auto (4:3 or 3:2)", "EmuCore/GS", "AspectRatio", "Auto 4:3/3:2"),
            F("4-3", "4:3", "EmuCore/GS", "AspectRatio", "4:3"),
            F("16-9", "16:9", "EmuCore/GS", "AspectRatio", "16:9"),
        ], DefaultValue: "auto"),
        EmulatorOption.ConfigSwitch("widescreen", "Widescreen patches", "Lets games that support it draw in true widescreen. Use it together with the 16:9 aspect ratio.",
            "EmuCore", "EnableWideScreenPatches", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("progressive", "Progressive-scan patches", "Removes the flicker of interlaced video in games that have a patch for it.",
            "EmuCore", "EnableNoInterlacingPatches", "true", "false", defaultValue: "off"),
    ];

    /// <summary>DuckStation: values in settings.ini.</summary>
    public static readonly IReadOnlyList<EmulatorOption> DuckStation =
    [
        FastBoot("PlayStation"),
        new("resolution", "Internal resolution", "How sharp the game is drawn: higher is sharper but needs a faster graphics card.",
        [
            F("auto", "Auto (to fit the window)", "GPU", "ResolutionScale", "0"),
            F("1x", "1x (native)", "GPU", "ResolutionScale", "1"),
            F("2x", "2x", "GPU", "ResolutionScale", "2"),
            F("3x", "3x", "GPU", "ResolutionScale", "3"),
            F("4x", "4x", "GPU", "ResolutionScale", "4"),
            F("5x", "5x", "GPU", "ResolutionScale", "5"),
            F("6x", "6x", "GPU", "ResolutionScale", "6"),
            F("8x", "8x", "GPU", "ResolutionScale", "8"),
        ], DefaultValue: "1x"),
        EmulatorOption.ConfigSwitch("pgxp", "Geometry correction (PGXP)", "Makes 3D models steadier by correcting the PlayStation's rounding. A few games look wrong with it.",
            "GPU", "PGXPEnable", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("widescreen", "Widescreen hack", "Draws 3D games in true widescreen instead of stretching them. A few games look wrong with it.",
            "GPU", "WidescreenHack", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.",
            "Display", "VSync", "true", "false", defaultValue: "off"),
    ];

    /// <summary>Azahar: values in user/config/qt-config.ini (a Qt settings file).</summary>
    public static readonly IReadOnlyList<EmulatorOption> Azahar =
    [
        // Poor speed is most often down to these four: the graphics API and the way sound is made (checked against Azahar's source).
        new("api", "Graphics API", "Which graphics system Azahar draws with. If the game runs slowly or looks wrong, try the other one: which is faster depends on your graphics card and its driver.",
        [
            F("opengl", "OpenGL", "Renderer", "graphics_api", "1"),
            F("vulkan", "Vulkan", "Renderer", "graphics_api", "2"),
        ], DefaultValue: "opengl"),
        new("audio-emulation", "Sound emulation", "How the 3DS's sound chip is emulated. The default is fast; the others are more accurate but slower, and only a few games need them.",
        [
            F("hle", "Fast (HLE)", "Audio", "audio_emulation", "0"),
            F("lle", "Accurate (LLE)", "Audio", "audio_emulation", "1"),
            F("lle-threaded", "Accurate, on its own processor core (LLE multithreaded)", "Audio", "audio_emulation", "2"),
        ], DefaultValue: "hle"),
        new("audio-output", "Sound output", "Which sound system Azahar plays through. If the game stutters or crackles, try another; \"No sound\" shows whether the sound is what is slowing it down.",
        [
            F("auto", "Automatic", "Audio", "output_type", "0"),
            F("cubeb", "Cubeb", "Audio", "output_type", "2"),
            F("sdl", "SDL", "Audio", "output_type", "4"),
            F("openal", "OpenAL", "Audio", "output_type", "3"),
            F("none", "No sound", "Audio", "output_type", "1"),
        ], DefaultValue: "auto"),
        EmulatorOption.ConfigSwitch("stretching", "Stretch sound when the game runs slowly", "Slows the sound down to match a game that can't keep up, which avoids crackling.",
            "Audio", "enable_audio_stretching", "true", "false", defaultValue: "on"),
        EmulatorOption.ConfigSwitch("realtime-audio", "Keep sound at full speed", "Plays sound at normal speed even while the game runs slowly, instead of slowing it down with the game.",
            "Audio", "enable_realtime_audio", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("async-present", "Draw to the screen on a separate thread", "Usually makes the game smoother. Turn it off if the picture flickers or tears.",
            "Renderer", "async_presentation", "true", "false", defaultValue: "on"),
        EmulatorOption.ConfigSwitch("accurate-mul", "Accurate shader maths", "More exact graphics. Turning it off can be faster on a weak graphics card, but a few games look wrong.",
            "Renderer", "shaders_accurate_mul", "true", "false", defaultValue: "on"),
        new("resolution", "Internal resolution", "How sharp the game is drawn: higher is sharper but needs a faster graphics card.",
        [
            F("auto", "Auto (to fit the window)", "Renderer", "resolution_factor", "0"),
            F("1x", "1x (native)", "Renderer", "resolution_factor", "1"),
            F("2x", "2x", "Renderer", "resolution_factor", "2"),
            F("3x", "3x", "Renderer", "resolution_factor", "3"),
            F("4x", "4x", "Renderer", "resolution_factor", "4"),
            F("5x", "5x", "Renderer", "resolution_factor", "5"),
            F("6x", "6x", "Renderer", "resolution_factor", "6"),
        ], DefaultValue: "1x"),
        EmulatorOption.ConfigSwitch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.",
            "Renderer", "use_vsync", "true", "false", defaultValue: "on"),
        EmulatorOption.ConfigSwitch("integer", "Whole-number scaling", "Keeps pixels sharp and square by only scaling the picture by whole numbers (it may leave borders).",
            "Renderer", "use_integer_scaling", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("shaders", "Build shaders in the background", "Avoids the stutter when something new appears on screen, but things can flicker for a moment.",
            "Renderer", "async_shader_compilation", "true", "false", defaultValue: "off"),
        new("speed", "Speed limit", "How fast the game is allowed to run, as a percentage of the real console.",
        [
            F("100", "100% (as the console)", "Renderer", "frame_limit", "100"),
            F("150", "150%", "Renderer", "frame_limit", "150"),
            F("200", "200%", "Renderer", "frame_limit", "200"),
            F("300", "300%", "Renderer", "frame_limit", "300"),
        ], DefaultValue: "100"),
        EmulatorOption.ConfigSwitch("swap", "Swap the screens", "Puts the touch screen on top and the upper screen below.",
            "Layout", "swap_screen", "true", "false", defaultValue: "off"),
    ];

    /// <summary>RPCS3: values in config.yml (under Video).</summary>
    public static readonly IReadOnlyList<EmulatorOption> Rpcs3 =
    [
        new("resolution", "Resolution scale", "How sharp the game is drawn, as a percentage of its normal resolution: higher is sharper but needs a faster graphics card.",
        [
            F("100", "100% (native)", "Video", "Resolution Scale", "100"),
            F("150", "150%", "Video", "Resolution Scale", "150"),
            F("200", "200%", "Video", "Resolution Scale", "200"),
            F("300", "300%", "Video", "Resolution Scale", "300"),
            F("400", "400%", "Video", "Resolution Scale", "400"),
        ], DefaultValue: "100"),
        new("anisotropic", "Anisotropic filtering", "Keeps textures sharp at steep angles.",
        [
            F("auto", "Automatic (the game decides)", "Video", "Anisotropic Filter Override", "0"),
            F("2x", "2x", "Video", "Anisotropic Filter Override", "2"),
            F("4x", "4x", "Video", "Anisotropic Filter Override", "4"),
            F("8x", "8x", "Video", "Anisotropic Filter Override", "8"),
            F("16x", "16x", "Video", "Anisotropic Filter Override", "16"),
        ], DefaultValue: "auto"),
        EmulatorOption.ConfigSwitch("mtrsx", "Multithreaded graphics (RSX)", "Can make games faster on a computer with many processor cores; a few games become unstable.",
            "Video", "Multithreaded RSX", "true", "false", defaultValue: "off"),
    ];

    /// <summary>RetroArch: a command-line switch and values in retroarch.cfg (which has no sections).</summary>
    public static readonly IReadOnlyList<EmulatorOption> RetroArch =
    [
        EmulatorOption.Switch("verbose", "Detailed log", "Writes a more detailed log, for tracking down a problem.", "--verbose", "", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.", "", "video_vsync", "true", "false", defaultValue: "on"),
        EmulatorOption.ConfigSwitch("smooth", "Smooth the picture", "Blurs the pixels slightly (a bilinear filter) instead of leaving them sharp.", "", "video_smooth", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("integer", "Whole-number scaling", "Keeps pixels sharp and square by only scaling the picture by whole numbers (it may leave borders).", "", "video_scale_integer", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("rewind", "Rewind", "Lets you step back in time in games that support it. Uses more memory.", "", "rewind_enable", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("runahead", "Run-ahead (less input lag)", "Removes some of the delay between pressing a button and seeing it, in games that support it. Needs a faster computer.", "", "run_ahead_enabled", "true", "false", defaultValue: "off"),
    ];

    // ------------------------------------------------------------------ more emulators with settings-file options

    /// <summary>PPSSPP: values in memstick/PSP/SYSTEM/ppsspp.ini ([Graphics] and [Sound]).</summary>
    public static readonly IReadOnlyList<EmulatorOption> Ppsspp =
    [
        new("resolution", "Rendering resolution", "How sharp the game is drawn, as a multiple of the PSP's own screen: higher is sharper but needs a faster graphics card.",
        [
            F("auto", "Auto (to fit the window)", "Graphics", "InternalResolution", "0"),
            F("1x", "1x (480 x 272)", "Graphics", "InternalResolution", "1"),
            F("2x", "2x", "Graphics", "InternalResolution", "2"),
            F("3x", "3x", "Graphics", "InternalResolution", "3"),
            F("4x", "4x", "Graphics", "InternalResolution", "4"),
            F("5x", "5x", "Graphics", "InternalResolution", "5"),
            F("6x", "6x", "Graphics", "InternalResolution", "6"),
        ], DefaultValue: "auto"),
        new("filtering", "Texture filtering", "How textures are smoothed.",
        [
            F("auto", "Auto", "Graphics", "TextureFiltering", "1"),
            F("nearest", "Nearest (sharp pixels)", "Graphics", "TextureFiltering", "2"),
            F("linear", "Linear (smooth)", "Graphics", "TextureFiltering", "3"),
            F("best", "Auto, best quality", "Graphics", "TextureFiltering", "4"),
        ], DefaultValue: "auto"),
        new("anisotropic", "Anisotropic filtering", "Keeps textures sharp at steep angles.",
        [
            F("off", "Off", "Graphics", "AnisotropyLevel", "0"),
            F("2x", "2x", "Graphics", "AnisotropyLevel", "1"),
            F("4x", "4x", "Graphics", "AnisotropyLevel", "2"),
            F("8x", "8x", "Graphics", "AnisotropyLevel", "3"),
            F("16x", "16x", "Graphics", "AnisotropyLevel", "4"),
        ], DefaultValue: "16x"),
        EmulatorOption.ConfigSwitch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.",
            "Graphics", "VerticalSync", "True", "False", defaultValue: "on"),
        new("frameskip", "Frame skipping", "Draws only some of the frames to keep up on a slow computer.",
        [
            F("off", "Off", "Graphics", "FrameSkip", "0"),
            F("1", "Skip 1 frame in 2", "Graphics", "FrameSkip", "1"),
            F("2", "Skip 2 frames in 3", "Graphics", "FrameSkip", "2"),
            F("3", "Skip 3 frames in 4", "Graphics", "FrameSkip", "3"),
        ], DefaultValue: "off"),
        EmulatorOption.ConfigSwitch("sound", "Sound", "Turns the game's sound on or off.",
            "Sound", "Enable", "True", "False", defaultValue: "on"),
    ];

    private static OptionChoice MelonRenderer(string value, string label, string renderer, string useGl) =>
        new(value, label, "", Config: [new("3D", "Renderer", renderer), new("Screen", "UseGL", useGl)]);

    private static readonly string[] Months = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    /// <summary>A DS owner setting (language, birthday, colour): written with the switch that makes melonDS use it instead of the built-in firmware's.</summary>
    private static OptionChoice MelonFirmware(string value, string label, string key, string fileValue) =>
        new(value, label, "", Config: [new("Instance0.Firmware", key, fileValue), new("Instance0.Firmware", "OverrideSettings", "true")]);

    /// <summary>melonDS: values in melonDS.toml.</summary>
    public static readonly IReadOnlyList<EmulatorOption> MelonDs =
    [
        new("renderer", "3D renderer", "How the game's 3D graphics are drawn. Software works everywhere; the OpenGL ones are faster and can draw at a higher resolution.",
        [
            MelonRenderer("software", "Software", "0", "false"),
            MelonRenderer("opengl", "OpenGL", "1", "true"),
            MelonRenderer("opengl-compute", "OpenGL (compute shaders)", "2", "true"),
        ], DefaultValue: "software"),
        new("scale", "Resolution (OpenGL renderers)", "How sharp the 3D graphics are, as a multiple of the DS's own screen. Only used by the OpenGL renderers.",
        [
            F("1x", "1x (native)", "3D.GL", "ScaleFactor", "1"),
            F("2x", "2x", "3D.GL", "ScaleFactor", "2"),
            F("3x", "3x", "3D.GL", "ScaleFactor", "3"),
            F("4x", "4x", "3D.GL", "ScaleFactor", "4"),
            F("5x", "5x", "3D.GL", "ScaleFactor", "5"),
        ], DefaultValue: "1x"),
        EmulatorOption.ConfigSwitch("threaded", "Software renderer on a second core", "Lets the software renderer use another processor core, which makes it faster.",
            "3D.Soft", "Threaded", "true", "false", defaultValue: "on"),
        EmulatorOption.ConfigSwitch("jit", "Faster processor emulation (JIT)", "Makes most games run much faster. A few games can crash with it; turn it off if one does.",
            "JIT", "Enable", "true", "false", defaultValue: "off"),
        new("layout", "Screen layout", "How the two screens are arranged.",
        [
            F("natural", "Natural (top above bottom)", "Instance0.Window0", "ScreenLayout", "0"),
            F("vertical", "Vertical", "Instance0.Window0", "ScreenLayout", "1"),
            F("horizontal", "Side by side", "Instance0.Window0", "ScreenLayout", "2"),
            F("hybrid", "Hybrid (one large, two small)", "Instance0.Window0", "ScreenLayout", "3"),
        ], DefaultValue: "natural"),
        new("sizing", "Screen sizes", "How the window's space is shared between the two screens.",
        [
            F("even", "Both the same size", "Instance0.Window0", "ScreenSizing", "0"),
            F("top", "Emphasise the top screen", "Instance0.Window0", "ScreenSizing", "1"),
            F("bottom", "Emphasise the bottom screen", "Instance0.Window0", "ScreenSizing", "2"),
            F("top-only", "Top screen only", "Instance0.Window0", "ScreenSizing", "4"),
            F("bottom-only", "Bottom screen only", "Instance0.Window0", "ScreenSizing", "5"),
        ], DefaultValue: "even"),
        new("rotation", "Screen rotation", "Turns the screens, for games played on their side.",
        [
            F("0", "None", "Instance0.Window0", "ScreenRotation", "0"),
            F("90", "90\u00b0", "Instance0.Window0", "ScreenRotation", "1"),
            F("180", "180\u00b0", "Instance0.Window0", "ScreenRotation", "2"),
            F("270", "270\u00b0", "Instance0.Window0", "ScreenRotation", "3"),
        ], DefaultValue: "0"),
        EmulatorOption.ConfigSwitch("integer", "Whole-number scaling", "Keeps pixels sharp and square by only scaling the picture by whole numbers (it may leave borders).",
            "Instance0.Window0", "IntegerScaling", "true", "false", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("swap", "Swap the screens", "Puts the touch screen on top and the upper screen below.",
            "Instance0.Window0", "ScreenSwap", "true", "false", defaultValue: "off"),
        new("language", "Language", "The DS's own language, which games that follow it use. melonDS only uses this, and the birthday and colour below, when it is also told to (the app does that for you).",
        [
            MelonFirmware("japanese", "Japanese", "Language", "0"), MelonFirmware("english", "English", "Language", "1"), MelonFirmware("french", "French", "Language", "2"),
            MelonFirmware("german", "German", "Language", "3"), MelonFirmware("italian", "Italian", "Language", "4"), MelonFirmware("spanish", "Spanish", "Language", "5"),
        ], DefaultValue: "english"),
        new("colour", "Favourite colour", "The colour the DS's menus and some games use for you.",
        [
            MelonFirmware("grey", "Grey", "FavouriteColour", "0"), MelonFirmware("brown", "Brown", "FavouriteColour", "1"), MelonFirmware("red", "Red", "FavouriteColour", "2"),
            MelonFirmware("pink", "Pink", "FavouriteColour", "3"), MelonFirmware("orange", "Orange", "FavouriteColour", "4"), MelonFirmware("yellow", "Yellow", "FavouriteColour", "5"),
            MelonFirmware("lime", "Lime", "FavouriteColour", "6"), MelonFirmware("light-green", "Light green", "FavouriteColour", "7"), MelonFirmware("green", "Green", "FavouriteColour", "8"),
            MelonFirmware("turquoise", "Turquoise", "FavouriteColour", "9"), MelonFirmware("light-blue", "Light blue", "FavouriteColour", "10"), MelonFirmware("blue", "Blue", "FavouriteColour", "11"),
            MelonFirmware("dark-blue", "Dark blue", "FavouriteColour", "12"), MelonFirmware("violet", "Violet", "FavouriteColour", "13"), MelonFirmware("purple", "Purple", "FavouriteColour", "14"),
            MelonFirmware("magenta", "Magenta", "FavouriteColour", "15"),
        ], DefaultValue: "grey"),
        new("birthday-month", "Birthday month", "The month of the DS owner's birthday, which some games use.",
            Months.Select((m, i) => MelonFirmware((i + 1).ToString(), m, "BirthdayMonth", (i + 1).ToString())).ToArray(), DefaultValue: "1"),
        new("birthday-day", "Birthday day", "The day of the month of the DS owner's birthday.",
            Enumerable.Range(1, 31).Select(d => MelonFirmware(d.ToString(), d.ToString(), "BirthdayDay", d.ToString())).ToArray(), DefaultValue: "1"),
    ];

    /// <summary>Cemu: elements in portable/settings.xml (an XML file; see ConfigFormat.Xml).</summary>
    public static readonly IReadOnlyList<EmulatorOption> Cemu =
    [
        new("api", "Graphics API", "Which graphics system Cemu draws with. If a game runs slowly or looks wrong, try the other one.",
        [
            F("vulkan", "Vulkan", "Graphic", "api", "1"),
            F("opengl", "OpenGL", "Graphic", "api", "0"),
        ], DefaultValue: "vulkan"),
        EmulatorOption.ConfigSwitch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.",
            "Graphic", "VSync", "1", "0", defaultValue: "off"),
        EmulatorOption.ConfigSwitch("async", "Build shaders in the background", "Avoids the stutter when something new appears on screen, but things can flicker for a moment.",
            "Graphic", "AsyncCompile", "true", "false", defaultValue: "on"),
        new("upscale", "Upscaling filter", "How the picture is enlarged to the window.",
        [
            F("linear", "Bilinear", "Graphic", "UpscaleFilter", "0"),
            F("bicubic", "Bicubic", "Graphic", "UpscaleFilter", "1"),
            F("hermite", "Bicubic (Hermite)", "Graphic", "UpscaleFilter", "2"),
            F("nearest", "Nearest (sharp pixels)", "Graphic", "UpscaleFilter", "3"),
        ], DefaultValue: "hermite"),
        new("fullscreen", "Picture in full screen", "Whether the picture keeps its shape or fills the screen.",
        [
            F("keep", "Keep the aspect ratio", "Graphic", "FullscreenScaling", "0"),
            F("stretch", "Stretch to fill the screen", "Graphic", "FullscreenScaling", "1"),
        ], DefaultValue: "keep"),
        new("volume", "Volume", "How loud the game is. Cemu's own level is low (20%); the app starts it at 100%, and the system's volume still applies.",
        [
            F("100", "100%", "Audio", "TVVolume", "100"), F("75", "75%", "Audio", "TVVolume", "75"),
            F("50", "50%", "Audio", "TVVolume", "50"), F("25", "25%", "Audio", "TVVolume", "25"),
        ], DefaultValue: "100"),
        new("downscale", "Downscaling filter", "How the picture is made smaller when the window is smaller than the game.",
        [
            F("linear", "Bilinear", "Graphic", "DownscaleFilter", "0"),
            F("bicubic", "Bicubic", "Graphic", "DownscaleFilter", "1"),
            F("hermite", "Bicubic (Hermite)", "Graphic", "DownscaleFilter", "2"),
            F("nearest", "Nearest (sharp pixels)", "Graphic", "DownscaleFilter", "3"),
        ], DefaultValue: "linear"),
        EmulatorOption.ConfigSwitch("fps", "Show the frame rate", "Shows how many pictures a second Cemu draws, in a corner of the screen.",
            "Graphic/Overlay", "FPS", "true", "false", defaultValue: "on"),
        new("language", "Wii U language", "The language the Wii U itself uses, which games follow when they have it.",
        [
            F("en", "English", "", "console_language", "1"), F("ja", "Japanese", "", "console_language", "0"), F("fr", "French", "", "console_language", "2"),
            F("de", "German", "", "console_language", "3"), F("it", "Italian", "", "console_language", "4"), F("es", "Spanish", "", "console_language", "5"),
            F("zh", "Chinese (simplified)", "", "console_language", "6"), F("ko", "Korean", "", "console_language", "7"), F("nl", "Dutch", "", "console_language", "8"),
            F("pt", "Portuguese", "", "console_language", "9"), F("ru", "Russian", "", "console_language", "10"), F("zht", "Chinese (traditional)", "", "console_language", "11"),
        ], DefaultValue: "en"),
    ];

    /// <summary>xemu: values in xemu.toml (strings are single-quoted, as TOML wants).</summary>
    public static readonly IReadOnlyList<EmulatorOption> Xemu =
    [
        new("renderer", "Graphics renderer", "Which graphics system xemu draws with. Vulkan is usually faster on a recent graphics card; OpenGL is xemu's own default and works almost everywhere.",
        [
            F("opengl", "OpenGL", "display", "renderer", "'OPENGL'"),
            F("vulkan", "Vulkan", "display", "renderer", "'VULKAN'"),
        ], DefaultValue: "opengl"),
        new("scale", "Render resolution", "How sharp the game is drawn, as a multiple of the Xbox's own resolution: higher is sharper but needs a faster graphics card.",
        [
            F("1x", "1x (native)", "display.quality", "surface_scale", "1"),
            F("2x", "2x (720p)", "display.quality", "surface_scale", "2"),
            F("3x", "3x (1080p)", "display.quality", "surface_scale", "3"),
            F("4x", "4x", "display.quality", "surface_scale", "4"),
        ], DefaultValue: "1x"),
        new("aspect", "Aspect ratio", "The shape of the picture.",
        [
            F("auto", "Automatic", "display.ui", "aspect_ratio", "'auto'"),
            F("native", "Native (as the game draws it)", "display.ui", "aspect_ratio", "'native'"),
            F("4-3", "4:3", "display.ui", "aspect_ratio", "'4x3'"),
            F("16-9", "16:9", "display.ui", "aspect_ratio", "'16x9'"),
        ], DefaultValue: "auto"),
        new("fit", "Fit to the window", "How the picture is placed in the window.",
        [
            F("scale", "Scale to fit", "display.ui", "fit", "'scale'"),
            F("center", "Centre at its own size", "display.ui", "fit", "'center'"),
            F("stretch", "Stretch to fill", "display.ui", "fit", "'stretch'"),
        ], DefaultValue: "scale"),
        EmulatorOption.ConfigSwitch("vsync", "Wait for vertical sync", "Stops the picture tearing, at a small cost in smoothness.",
            "display.window", "vsync", "true", "false", defaultValue: "on"),
    ];
}
