using System.Xml.Linq;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator configuration.</summary>
public sealed class EmulatorConfigTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-cfg-" + Guid.NewGuid().ToString("N"));
    public EmulatorConfigTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string platform, int romId) => new()
    {
        RomPath = Path.Combine(_root, "Game.rom"), InstallDir = _root, ExePath = Path.Combine(_root, "emu.exe"), PlatformSlug = platform,
        RomId = romId, BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows,
    };

    private static EmulatorDefinition Emu(string id) => EmulatorCatalog.ById(id)!;

    private string Read(string relative) => File.ReadAllText(Path.Combine(_root, relative));

    private void Write(string relative, string text)
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }


    [Fact]
    public void The_melonDS_owner_settings_are_written_with_the_switch_that_makes_melonDS_use_them()
    {
        Write("melonDS.toml", "[Instance0.Firmware]\nUsername = \"ijacks\"\nLanguage = 1\nFavouriteColour = 0\nBirthdayMonth = 1\nBirthdayDay = 1\n");
        AppSettings s = new();
        s.SetOptionForPlatform("nds", "melonds", "language", "french");
        s.SetOptionForPlatform("nds", "melonds", "colour", "magenta");
        s.SetOptionForPlatform("nds", "melonds", "birthday-month", "11");
        s.SetOptionForPlatform("nds", "melonds", "birthday-day", "29");

        EmulatorConfigApplier.Apply(s, Emu("melonds"), Context("nds", 4));

        IniFile ini = new(Path.Combine(_root, "melonDS.toml"));
        Assert.Equal("2", ini.Get("Instance0.Firmware", "Language"));
        Assert.Equal("15", ini.Get("Instance0.Firmware", "FavouriteColour"));
        Assert.Equal("11", ini.Get("Instance0.Firmware", "BirthdayMonth"));
        Assert.Equal("29", ini.Get("Instance0.Firmware", "BirthdayDay"));
        Assert.Equal("true", ini.Get("Instance0.Firmware", "OverrideSettings"));
        Assert.Equal("\"ijacks\"", ini.Get("Instance0.Firmware", "Username"));      // the name is left as it was

        // choosing nothing again puts melonDS's own defaults back
        AppSettings back = new() { AppliedConfigOptions = s.AppliedConfigOptions };
        EmulatorConfigApplier.Apply(back, Emu("melonds"), Context("nds", 4));
        ini = new IniFile(Path.Combine(_root, "melonDS.toml"));
        Assert.Equal("1", ini.Get("Instance0.Firmware", "Language"));
        Assert.Equal("0", ini.Get("Instance0.Firmware", "FavouriteColour"));
        Assert.Equal("1", ini.Get("Instance0.Firmware", "BirthdayMonth"));
        Assert.Equal("1", ini.Get("Instance0.Firmware", "BirthdayDay"));
    }

    [Fact]
    public void melonDS_offers_the_language_colour_and_birthday_with_the_right_number_of_choices()
    {
        Dictionary<string, EmulatorOption> options = Emu("melonds").Options.ToDictionary(o => o.Id);
        Assert.Equal(6, options["language"].ChoicesFor(EmulatorHost.Windows).Count);
        Assert.Equal(16, options["colour"].ChoicesFor(EmulatorHost.Windows).Count);
        Assert.Equal(12, options["birthday-month"].ChoicesFor(EmulatorHost.Windows).Count);
        Assert.Equal(31, options["birthday-day"].ChoicesFor(EmulatorHost.Windows).Count);
    }
    // ------------------------------------------------------------------ each file format

    [Fact]
    public void A_choice_is_written_into_the_emulators_ini_file_and_everything_else_in_it_is_kept()
    {
        Write("settings.ini", "[Main]\nStartFullscreen = true\n[GPU]\nRenderer = Vulkan\nResolutionScale = 1\n");
        AppSettings s = new();
        s.SetOptionForPlatform("psx", "duckstation", "resolution", "3x");

        bool changed = EmulatorConfigApplier.Apply(s, Emu("duckstation"), Context("psx", 5));

        IniFile ini = new(Path.Combine(_root, "settings.ini"));
        Assert.Equal("3", ini.Get("GPU", "ResolutionScale"));
        Assert.Equal("Vulkan", ini.Get("GPU", "Renderer"));            // untouched
        Assert.Equal("true", ini.Get("Main", "StartFullscreen"));
        Assert.True(changed);                                           // the record of what was written changed, so it is saved
        Assert.Equal("3x", s.AppliedConfigOptions["duckstation|resolution"]);
    }

    [Fact]
    public void A_qt_settings_file_gets_its_default_marker_cleared_along_with_the_value()
    {
        Write("user/config/qt-config.ini", "[Renderer]\nresolution_factor\\default=true\nresolution_factor=1\nuse_vsync\\default=true\nuse_vsync=true\n");
        AppSettings s = new();
        s.SetOptionForGame(7, "azahar", "resolution", "3x");
        s.SetOptionForGame(7, "azahar", "vsync", "off");

        EmulatorConfigApplier.Apply(s, Emu("azahar"), Context("3ds", 7));

        IniFile ini = new(Path.Combine(_root, "user", "config", "qt-config.ini"));
        Assert.Equal("false", ini.Get("Renderer", "resolution_factor\\default"));   // without this Azahar would ignore the value
        Assert.Equal("3", ini.Get("Renderer", "resolution_factor"));
        Assert.Equal("false", ini.Get("Renderer", "use_vsync"));
    }

    [Fact]
    public void A_flat_file_such_as_retroarchs_gets_quoted_values_and_no_sections()
    {
        Write("retroarch.cfg", "video_fullscreen = \"true\"\n");
        AppSettings s = new();
        s.SetOptionForPlatform("snes", "retroarch", "smooth", "on");
        s.SetOptionForPlatform("snes", "retroarch", "rewind", "on");

        EmulatorConfigApplier.Apply(s, Emu("retroarch"), Context("snes", 1));

        string text = Read("retroarch.cfg");
        Assert.Contains("video_smooth = \"true\"", text);
        Assert.Contains("rewind_enable = \"true\"", text);
        Assert.Contains("video_fullscreen = \"true\"", text);          // kept
        Assert.DoesNotContain("[", text);
    }

    [Fact]
    public void A_yaml_file_such_as_rpcs3s_changes_only_the_values_chosen()
    {
        LaunchContext ctx = Context("ps3", 9);
        string file = Rpcs3Setup.ConfigFile(ctx);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "Core:\n  PPU Decoder: Recompiler (LLVM)\nVideo:\n  Renderer: Vulkan\n  Resolution Scale: 100\n  Anisotropic Filter Override: 0\n");
        AppSettings s = new();
        s.SetOptionForGame(9, "rpcs3", "resolution", "200");
        s.SetOptionForGame(9, "rpcs3", "mtrsx", "on");

        EmulatorConfigApplier.Apply(s, Emu("rpcs3"), ctx);

        YamlSettings yaml = new(file);
        Assert.Equal("200", yaml.Get("Video", "Resolution Scale"));
        Assert.Equal("true", yaml.Get("Video", "Multithreaded RSX"));
        Assert.Equal("Vulkan", yaml.Get("Video", "Renderer"));
        Assert.Equal("0", yaml.Get("Video", "Anisotropic Filter Override"));
        Assert.Equal("Recompiler (LLVM)", yaml.Get("Core", "PPU Decoder"));
    }

    [Fact]
    public void Azahars_graphics_api_and_sound_settings_use_the_values_its_source_defines()
    {
        Write("user/config/qt-config.ini", "[Renderer]\ngraphics_api\\default=true\ngraphics_api=1\n[Audio]\naudio_emulation\\default=true\naudio_emulation=0\noutput_type\\default=true\noutput_type=0\n");
        AppSettings s = new();
        s.SetOptionForGame(7, "azahar", "api", "vulkan");
        s.SetOptionForGame(7, "azahar", "audio-emulation", "lle-threaded");
        s.SetOptionForGame(7, "azahar", "audio-output", "sdl");
        s.SetOptionForGame(7, "azahar", "realtime-audio", "on");
        s.SetOptionForGame(7, "azahar", "stretching", "off");

        EmulatorConfigApplier.Apply(s, Emu("azahar"), Context("3ds", 7));

        IniFile ini = new(Path.Combine(_root, "user", "config", "qt-config.ini"));
        Assert.Equal("2", ini.Get("Renderer", "graphics_api"));          // Software 0, OpenGL 1, Vulkan 2
        Assert.Equal("false", ini.Get("Renderer", "graphics_api\\default"));
        Assert.Equal("2", ini.Get("Audio", "audio_emulation"));          // HLE 0, LLE 1, LLE multithreaded 2
        Assert.Equal("4", ini.Get("Audio", "output_type"));              // Auto 0, none 1, Cubeb 2, OpenAL 3, SDL 4
        Assert.Equal("true", ini.Get("Audio", "enable_realtime_audio"));
        Assert.Equal("false", ini.Get("Audio", "enable_audio_stretching"));

        // a later game that asks for nothing gets Azahar's own defaults back
        EmulatorConfigApplier.Apply(s, Emu("azahar"), Context("3ds", 8));
        IniFile back = new(Path.Combine(_root, "user", "config", "qt-config.ini"));
        Assert.Equal("1", back.Get("Renderer", "graphics_api"));
        Assert.Equal("0", back.Get("Audio", "audio_emulation"));
        Assert.Equal("0", back.Get("Audio", "output_type"));
        Assert.Equal("false", back.Get("Audio", "enable_realtime_audio"));
    }

    [Fact]
    public void Azahar_offers_the_graphics_api_and_the_sound_options_with_their_defaults()
    {
        Dictionary<string, EmulatorOption> options = Emu("azahar").Options.ToDictionary(o => o.Id);
        foreach (string? id in new[] { "api", "audio-emulation", "audio-output", "stretching", "realtime-audio" })
            Assert.True(options.ContainsKey(id), id);
        Assert.Equal("opengl", options["api"].DefaultValue);
        Assert.Equal("hle", options["audio-emulation"].DefaultValue);
        Assert.Equal("auto", options["audio-output"].DefaultValue);
        Assert.Equal(["opengl", "vulkan"], options["api"].Choices.Select(c => c.Value));
        Assert.Equal("none", options["audio-output"].Choices.Last().Value);       // to tell whether the sound is the slow part
    }

    [Fact]
    public void Cemus_xml_settings_file_gets_the_elements_it_needs_and_keeps_everything_else()
    {
        string portable = Path.Combine(_root, "portable");
        Directory.CreateDirectory(portable);
        File.WriteAllText(Path.Combine(portable, "settings.xml"),
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<content>\n\t<check_update>false</check_update>\n\t<Graphic>\n\t\t<api>1</api>\n\t\t<VSync>0</VSync>\n\t</Graphic>\n</content>\n");
        AppSettings s = new();
        s.SetOptionForGame(4, "cemu", "api", "opengl");
        s.SetOptionForGame(4, "cemu", "vsync", "on");
        s.SetOptionForGame(4, "cemu", "upscale", "nearest");     // not in the file yet: created

        EmulatorConfigApplier.Apply(s, Emu("cemu"), Context("wiiu", 4));

        XDocument xml = System.Xml.Linq.XDocument.Load(Path.Combine(portable, "settings.xml"));
        XElement graphic = xml.Root!.Element("Graphic")!;
        Assert.Equal("0", graphic.Element("api")!.Value);                 // OpenGL
        Assert.Equal("1", graphic.Element("VSync")!.Value);
        Assert.Equal("3", graphic.Element("UpscaleFilter")!.Value);       // nearest neighbour
        Assert.Equal("false", xml.Root.Element("check_update")!.Value);   // untouched
        Assert.Equal("content", xml.Root.Name.LocalName);

        // a later game that asks for nothing gets Cemu's own defaults back
        EmulatorConfigApplier.Apply(s, Emu("cemu"), Context("wiiu", 5));
        XElement back = System.Xml.Linq.XDocument.Load(Path.Combine(portable, "settings.xml")).Root!.Element("Graphic")!;
        Assert.Equal("1", back.Element("api")!.Value);                    // Vulkan
        Assert.Equal("0", back.Element("VSync")!.Value);
        Assert.Equal("2", back.Element("UpscaleFilter")!.Value);          // Hermite
    }

    [Fact]
    public void Cemus_file_is_created_with_a_root_when_it_does_not_exist_yet()
    {
        string path = Path.Combine(_root, "new", "settings.xml");
        EmulatorConfigApplier.Write(ConfigFormat.Xml, path, [new ConfigWrite("Graphic", "api", "0"), new ConfigWrite("Audio", "delay", "3")]);
        XDocument xml = System.Xml.Linq.XDocument.Load(path);
        Assert.Equal("0", xml.Root!.Element("Graphic")!.Element("api")!.Value);
        Assert.Equal("3", xml.Root.Element("Audio")!.Element("delay")!.Value);
    }

    [Fact]
    public void Melonds_3d_renderer_choice_writes_the_renderer_and_whether_opengl_is_used_and_nested_sections_are_found()
    {
        Write("melonDS.toml", "[3D]\nRenderer = 0\n[3D.GL]\nScaleFactor = 1\n[Instance0.Window0]\nScreenLayout = 0\nScreenSizing = 0\n[JIT]\nEnable = false\n[Screen]\nUseGL = false\n");
        AppSettings s = new();
        s.SetOptionForPlatform("nds", "melonds", "renderer", "opengl-compute");
        s.SetOptionForPlatform("nds", "melonds", "scale", "3x");
        s.SetOptionForPlatform("nds", "melonds", "layout", "horizontal");
        s.SetOptionForPlatform("nds", "melonds", "jit", "on");

        EmulatorConfigApplier.Apply(s, Emu("melonds"), Context("nds", 1));

        IniFile ini = new(Path.Combine(_root, "melonDS.toml"));
        Assert.Equal("2", ini.Get("3D", "Renderer"));                    // software 0, OpenGL 1, OpenGL compute 2
        Assert.Equal("true", ini.Get("Screen", "UseGL"));
        Assert.Equal("3", ini.Get("3D.GL", "ScaleFactor"));
        Assert.Equal("2", ini.Get("Instance0.Window0", "ScreenLayout")); // natural 0, vertical 1, horizontal 2, hybrid 3
        Assert.Equal("0", ini.Get("Instance0.Window0", "ScreenSizing")); // untouched
        Assert.Equal("true", ini.Get("JIT", "Enable"));

        EmulatorConfigApplier.Apply(s, Emu("melonds"), Context("nds", 2));   // clear nothing: platform choices still apply
        s.SetOptionForPlatform("nds", "melonds", "renderer", null);
        EmulatorConfigApplier.Apply(s, Emu("melonds"), Context("nds", 2));
        IniFile after = new(Path.Combine(_root, "melonDS.toml"));
        Assert.Equal("0", after.Get("3D", "Renderer"));                  // back to software
        Assert.Equal("false", after.Get("Screen", "UseGL"));
    }

    [Fact]
    public void Ppsspp_values_go_into_graphics_and_sound()
    {
        Write("memstick/PSP/SYSTEM/ppsspp.ini", "[General]\nFirstRun = False\n[Graphics]\nInternalResolution = 0\nFullScreen = True\n");
        AppSettings s = new();
        s.SetOptionForGame(6, "ppsspp", "resolution", "4x");
        s.SetOptionForGame(6, "ppsspp", "vsync", "off");
        s.SetOptionForGame(6, "ppsspp", "sound", "off");
        s.SetOptionForGame(6, "ppsspp", "frameskip", "2");

        EmulatorConfigApplier.Apply(s, Emu("ppsspp"), Context("psp", 6));

        IniFile ini = new(Path.Combine(_root, "memstick", "PSP", "SYSTEM", "ppsspp.ini"));
        Assert.Equal("4", ini.Get("Graphics", "InternalResolution"));
        Assert.Equal("False", ini.Get("Graphics", "VerticalSync"));
        Assert.Equal("2", ini.Get("Graphics", "FrameSkip"));
        Assert.Equal("False", ini.Get("Sound", "Enable"));
        Assert.Equal("True", ini.Get("Graphics", "FullScreen"));        // untouched
    }

    [Fact]
    public void Xemu_strings_are_written_as_toml_strings()
    {
        Write("xemu.toml", "[display.ui]\naspect_ratio = 'auto'\n[display.quality]\nsurface_scale = 1\n");
        AppSettings s = new();
        s.SetOptionForPlatform("xbox", "xemu", "aspect", "16-9");
        s.SetOptionForPlatform("xbox", "xemu", "scale", "2x");

        EmulatorConfigApplier.Apply(s, Emu("xemu"), Context("xbox", 3));

        IniFile ini = new(Path.Combine(_root, "xemu.toml"));
        Assert.Equal("'16x9'", ini.Get("display.ui", "aspect_ratio"));  // quoted: xemu would reject a bare word
        Assert.Equal("2", ini.Get("display.quality", "surface_scale"));
    }

    [Fact]
    public void Xemu_can_use_Vulkan_instead_of_OpenGL()
    {
        Write("xemu.toml", "[display]\nrenderer = 'OPENGL'\n");
        AppSettings s = new();
        s.SetOptionForPlatform("xbox", "xemu", "renderer", "vulkan");

        EmulatorConfigApplier.Apply(s, Emu("xemu"), Context("xbox", 3));

        Assert.Equal("'VULKAN'", new IniFile(Path.Combine(_root, "xemu.toml")).Get("display", "renderer"));
        Assert.Equal("opengl", Emu("xemu").Options.Single(o => o.Id == "renderer").DefaultValue);
    }

    [Fact]
    public void The_values_for_the_newer_emulators_use_the_numbers_their_sources_define()
    {
        Dictionary<string, EmulatorOption> melon = Emu("melonds").Options.ToDictionary(o => o.Id);
        Assert.Equal(["0", "1", "2"], melon["renderer"].Choices.Select(c => c.Config!.Single(w => w.Key == "Renderer").Value));
        Assert.Equal(["0", "1", "2", "3"], melon["layout"].Choices.Select(c => c.Config!.Single().Value));
        Assert.Equal(["0", "1", "2", "4", "5"], melon["sizing"].Choices.Select(c => c.Config!.Single().Value));   // 3 is "auto", which the layout code ignores
        Assert.Equal("software", melon["renderer"].DefaultValue);
        Assert.Equal(["1", "0"], Emu("cemu").Options.Single(o => o.Id == "api").Choices.Select(c => c.Config!.Single().Value));   // Vulkan 1, OpenGL 0
        Assert.Equal("vulkan", Emu("cemu").Options.Single(o => o.Id == "api").DefaultValue);
        Assert.Equal("auto", Emu("ppsspp").Options.Single(o => o.Id == "resolution").DefaultValue);
        Assert.Equal("on", Emu("xemu").Options.Single(o => o.Id == "vsync").DefaultValue);
    }

    [Fact]
    public void Pcsx2_values_go_into_its_own_sections()
    {
        Write("inis/PCSX2.ini", "[UI]\nSettingsVersion = 1\n[EmuCore/GS]\nupscale_multiplier = 1\nAspectRatio = Auto 4:3/3:2\n");
        AppSettings s = new();
        s.SetOptionForPlatform("ps2", "pcsx2", "resolution", "4x");
        s.SetOptionForPlatform("ps2", "pcsx2", "aspect", "16-9");
        s.SetOptionForPlatform("ps2", "pcsx2", "widescreen", "on");

        EmulatorConfigApplier.Apply(s, Emu("pcsx2"), Context("ps2", 3));

        IniFile ini = new(Path.Combine(_root, "inis", "PCSX2.ini"));
        Assert.Equal("4", ini.Get("EmuCore/GS", "upscale_multiplier"));
        Assert.Equal("16:9", ini.Get("EmuCore/GS", "AspectRatio"));
        Assert.Equal("true", ini.Get("EmuCore", "EnableWideScreenPatches"));
        Assert.Equal("1", ini.Get("UI", "SettingsVersion"));
    }

    // ------------------------------------------------------------------ one file, many games

    [Fact]
    public void A_game_that_needs_nothing_gets_the_default_back_after_one_that_changed_it_and_then_the_file_is_left_alone()
    {
        Write("settings.ini", "[GPU]\nResolutionScale = 1\n");
        AppSettings s = new();
        s.SetOptionForGame(1, "duckstation", "resolution", "4x");
        EmulatorDefinition duck = Emu("duckstation");
        string Scale() => new IniFile(Path.Combine(_root, "settings.ini")).Get("GPU", "ResolutionScale")!;

        EmulatorConfigApplier.Apply(s, duck, Context("psx", 1));       // game 1 wants 4x
        Assert.Equal("4", Scale());

        bool changed = EmulatorConfigApplier.Apply(s, duck, Context("psx", 2));   // game 2 asks for nothing: 4x must not leak into it
        Assert.Equal("1", Scale());                                     // the emulator's own default, put back
        Assert.True(changed);
        Assert.DoesNotContain("duckstation|resolution", s.AppliedConfigOptions.Keys);

        // the player now changes it inside the emulator; the app has nothing recorded, so it must not touch it again
        Write("settings.ini", "[GPU]\nResolutionScale = 6\n");
        Assert.False(EmulatorConfigApplier.Apply(s, duck, Context("psx", 2)));
        Assert.Equal("6", Scale());
    }

    [Fact]
    public void Settings_the_app_never_wrote_are_never_touched()
    {
        Write("settings.ini", "[GPU]\nResolutionScale = 5\nPGXPEnable = true\n");
        bool changed = EmulatorConfigApplier.Apply(new AppSettings(), Emu("duckstation"), Context("psx", 1));
        Assert.False(changed);
        Assert.Equal("[GPU]\nResolutionScale = 5\nPGXPEnable = true\n", Read("settings.ini").Replace("\r\n", "\n"));
        Assert.False(File.Exists(Path.Combine(_root, "retroarch.cfg")));    // and no file is created when there is nothing to write
    }

    [Fact]
    public void The_games_own_choice_beats_its_platforms_and_another_game_follows_the_platform()
    {
        Write("settings.ini", "[GPU]\nResolutionScale = 1\n");
        AppSettings s = new();
        s.SetOptionForPlatform("psx", "duckstation", "resolution", "2x");
        s.SetOptionForGame(1, "duckstation", "resolution", "6x");
        string Scale() => new IniFile(Path.Combine(_root, "settings.ini")).Get("GPU", "ResolutionScale")!;

        EmulatorConfigApplier.Apply(s, Emu("duckstation"), Context("psx", 1));
        Assert.Equal("6", Scale());
        EmulatorConfigApplier.Apply(s, Emu("duckstation"), Context("psx", 2));
        Assert.Equal("2", Scale());
    }

    [Fact]
    public void A_settings_file_option_adds_nothing_to_the_command_line()
    {
        AppSettings s = new();
        s.SetOptionForPlatform("psx", "duckstation", "resolution", "4x");
        s.SetOptionForPlatform("psx", "duckstation", "pgxp", "on");
        s.SetOptionForPlatform("psx", "duckstation", "fastboot", "on");      // this one is a command-line switch

        Assert.Equal("-fastboot", EmulatorOptionPolicy.BuildArguments(s, Emu("duckstation"), EmulatorHost.Windows, "psx", 1));
    }

    // ------------------------------------------------------------------ the emulators' own defaults are known and shown

    [Fact]
    public void The_defaults_recorded_match_what_the_emulators_themselves_start_with()
    {
        // from the settings files / sources the options were checked against
        Assert.Equal("1x", Emu("dolphin").Options.Single(o => o.Id == "resolution").DefaultValue);
        Assert.Equal("off", Emu("dolphin").Options.Single(o => o.Id == "vsync").DefaultValue);
        Assert.Equal("on", Emu("xenia").Options.Single(o => o.Id == "vsync").DefaultValue);
        Assert.Equal("720", Emu("xenia").Options.Single(o => o.Id == "display").DefaultValue);
        Assert.Equal("on", Emu("azahar").Options.Single(o => o.Id == "vsync").DefaultValue);
        Assert.Equal("100", Emu("azahar").Options.Single(o => o.Id == "speed").DefaultValue);
        Assert.Equal("100", Emu("rpcs3").Options.Single(o => o.Id == "resolution").DefaultValue);
        Assert.Equal("auto", Emu("pcsx2").Options.Single(o => o.Id == "aspect").DefaultValue);
        Assert.Equal("1x", Emu("duckstation").Options.Single(o => o.Id == "resolution").DefaultValue);
        // and where it isn't known (it depends on the computer, or couldn't be confirmed) none is claimed
        Assert.Null(Emu("dolphin").Options.Single(o => o.Id == "backend").DefaultValue);
        Assert.Null(Emu("pcsx2").Options.Single(o => o.Id == "fastboot").DefaultValue);
    }
}
