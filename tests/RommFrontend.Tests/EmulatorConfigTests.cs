using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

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
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    // ------------------------------------------------------------------ each file format

    [Fact]
    public void A_choice_is_written_into_the_emulators_ini_file_and_everything_else_in_it_is_kept()
    {
        Write("settings.ini", "[Main]\nStartFullscreen = true\n[GPU]\nRenderer = Vulkan\nResolutionScale = 1\n");
        var s = new AppSettings();
        s.SetOptionForPlatform("psx", "duckstation", "resolution", "3x");

        var changed = EmulatorConfigApplier.Apply(s, Emu("duckstation"), Context("psx", 5));

        var ini = new IniFile(Path.Combine(_root, "settings.ini"));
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
        var s = new AppSettings();
        s.SetOptionForGame(7, "azahar", "resolution", "3x");
        s.SetOptionForGame(7, "azahar", "vsync", "off");

        EmulatorConfigApplier.Apply(s, Emu("azahar"), Context("3ds", 7));

        var ini = new IniFile(Path.Combine(_root, "user", "config", "qt-config.ini"));
        Assert.Equal("false", ini.Get("Renderer", "resolution_factor\\default"));   // without this Azahar would ignore the value
        Assert.Equal("3", ini.Get("Renderer", "resolution_factor"));
        Assert.Equal("false", ini.Get("Renderer", "use_vsync"));
    }

    [Fact]
    public void A_flat_file_such_as_retroarchs_gets_quoted_values_and_no_sections()
    {
        Write("retroarch.cfg", "video_fullscreen = \"true\"\n");
        var s = new AppSettings();
        s.SetOptionForPlatform("snes", "retroarch", "smooth", "on");
        s.SetOptionForPlatform("snes", "retroarch", "rewind", "on");

        EmulatorConfigApplier.Apply(s, Emu("retroarch"), Context("snes", 1));

        var text = Read("retroarch.cfg");
        Assert.Contains("video_smooth = \"true\"", text);
        Assert.Contains("rewind_enable = \"true\"", text);
        Assert.Contains("video_fullscreen = \"true\"", text);          // kept
        Assert.DoesNotContain("[", text);
    }

    [Fact]
    public void A_yaml_file_such_as_rpcs3s_changes_only_the_values_chosen()
    {
        var ctx = Context("ps3", 9);
        var file = Rpcs3Setup.ConfigFile(ctx);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "Core:\n  PPU Decoder: Recompiler (LLVM)\nVideo:\n  Renderer: Vulkan\n  Resolution Scale: 100\n  Anisotropic Filter Override: 0\n");
        var s = new AppSettings();
        s.SetOptionForGame(9, "rpcs3", "resolution", "200");
        s.SetOptionForGame(9, "rpcs3", "mtrsx", "on");

        EmulatorConfigApplier.Apply(s, Emu("rpcs3"), ctx);

        var yaml = new YamlSettings(file);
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
        var s = new AppSettings();
        s.SetOptionForGame(7, "azahar", "api", "vulkan");
        s.SetOptionForGame(7, "azahar", "audio-emulation", "lle-threaded");
        s.SetOptionForGame(7, "azahar", "audio-output", "sdl");
        s.SetOptionForGame(7, "azahar", "realtime-audio", "on");
        s.SetOptionForGame(7, "azahar", "stretching", "off");

        EmulatorConfigApplier.Apply(s, Emu("azahar"), Context("3ds", 7));

        var ini = new IniFile(Path.Combine(_root, "user", "config", "qt-config.ini"));
        Assert.Equal("2", ini.Get("Renderer", "graphics_api"));          // Software 0, OpenGL 1, Vulkan 2
        Assert.Equal("false", ini.Get("Renderer", "graphics_api\\default"));
        Assert.Equal("2", ini.Get("Audio", "audio_emulation"));          // HLE 0, LLE 1, LLE multithreaded 2
        Assert.Equal("4", ini.Get("Audio", "output_type"));              // Auto 0, none 1, Cubeb 2, OpenAL 3, SDL 4
        Assert.Equal("true", ini.Get("Audio", "enable_realtime_audio"));
        Assert.Equal("false", ini.Get("Audio", "enable_audio_stretching"));

        // a later game that asks for nothing gets Azahar's own defaults back
        EmulatorConfigApplier.Apply(s, Emu("azahar"), Context("3ds", 8));
        var back = new IniFile(Path.Combine(_root, "user", "config", "qt-config.ini"));
        Assert.Equal("1", back.Get("Renderer", "graphics_api"));
        var back = new IniFile(Path.Combine(_root, "user", "config", "qt-config.ini"));
        Assert.Equal("0", back.Get("Audio", "audio_emulation"));
        Assert.Equal("0", back.Get("Audio", "output_type"));
        Assert.Equal("false", back.Get("Audio", "enable_realtime_audio"));
    }

    [Fact]
    public void Azahar_offers_the_graphics_api_and_the_sound_options_with_their_defaults()
    {
        var options = Emu("azahar").Options.ToDictionary(o => o.Id);
        foreach (var id in new[] { "api", "audio-emulation", "audio-output", "stretching", "realtime-audio" })
            Assert.True(options.ContainsKey(id), id);
        Assert.Equal("opengl", options["api"].DefaultValue);
        Assert.Equal("hle", options["audio-emulation"].DefaultValue);
        Assert.Equal("auto", options["audio-output"].DefaultValue);
        Assert.Equal(["opengl", "vulkan"], options["api"].Choices.Select(c => c.Value));
        Assert.Equal("none", options["audio-output"].Choices.Last().Value);       // to tell whether the sound is the slow part
    }

    [Fact]
    public void Pcsx2_values_go_into_its_own_sections()
    {
        Write("inis/PCSX2.ini", "[UI]\nSettingsVersion = 1\n[EmuCore/GS]\nupscale_multiplier = 1\nAspectRatio = Auto 4:3/3:2\n");
        var s = new AppSettings();
        s.SetOptionForPlatform("ps2", "pcsx2", "resolution", "4x");
        s.SetOptionForPlatform("ps2", "pcsx2", "aspect", "16-9");
        s.SetOptionForPlatform("ps2", "pcsx2", "widescreen", "on");

        EmulatorConfigApplier.Apply(s, Emu("pcsx2"), Context("ps2", 3));

        var ini = new IniFile(Path.Combine(_root, "inis", "PCSX2.ini"));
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
        var s = new AppSettings();
        s.SetOptionForGame(1, "duckstation", "resolution", "4x");
        var duck = Emu("duckstation");
        string Scale() => new IniFile(Path.Combine(_root, "settings.ini")).Get("GPU", "ResolutionScale")!;

        EmulatorConfigApplier.Apply(s, duck, Context("psx", 1));       // game 1 wants 4x
        Assert.Equal("4", Scale());

        var changed = EmulatorConfigApplier.Apply(s, duck, Context("psx", 2));   // game 2 asks for nothing: 4x must not leak into it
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
        var changed = EmulatorConfigApplier.Apply(new AppSettings(), Emu("duckstation"), Context("psx", 1));
        Assert.False(changed);
        Assert.Equal("[GPU]\nResolutionScale = 5\nPGXPEnable = true\n", Read("settings.ini").Replace("\r\n", "\n"));
        Assert.False(File.Exists(Path.Combine(_root, "retroarch.cfg")));    // and no file is created when there is nothing to write
    }

    [Fact]
    public void The_games_own_choice_beats_its_platforms_and_another_game_follows_the_platform()
    {
        Write("settings.ini", "[GPU]\nResolutionScale = 1\n");
        var s = new AppSettings();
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
        var s = new AppSettings();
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
