using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Who sets the controller up for a platform: the emulator itself (the default) or the app (Custom).</summary>
public sealed class ControllerModeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-mode-" + Guid.NewGuid().ToString("N"));

    public ControllerModeTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static readonly GamepadInfo Pad = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106, "0300fa67c82d0000631000001401780100", JoystickIndex: 1);

    private EmulatorManager Manager(AppSettings settings) => new(new AppPaths(_root), settings, EmulatorHost.Windows);

    [Fact]
    public void A_platform_starts_with_the_emulators_own_controls_and_the_choice_is_kept_per_platform()
    {
        AppSettings settings = new();
        Assert.Equal(ControllerMode.EmulatorOwn, settings.ControllerModeFor("snes"));
        settings.SetControllerMode("snes", ControllerMode.Custom);
        Assert.Equal(ControllerMode.Custom, settings.ControllerModeFor("snes"));
        Assert.Equal(ControllerMode.EmulatorOwn, settings.ControllerModeFor("genesis"));
        settings.SetControllerMode("snes", ControllerMode.EmulatorOwn);
        Assert.Equal(ControllerMode.EmulatorOwn, settings.ControllerModeFor("snes"));   // an explicit choice beats everything
    }

    [Fact]
    public void A_platform_the_player_had_already_remapped_stays_Custom_so_nothing_is_lost()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.North);
        Assert.Equal(ControllerMode.Custom, settings.ControllerModeFor("snes"));
        Assert.Equal(ControllerMode.EmulatorOwn, settings.ControllerModeFor("genesis"));
    }

    [Fact]
    public void With_the_emulators_own_controls_the_launch_knows_no_pad_and_no_choices()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.North);
        settings.SetControllerMode("snes", ControllerMode.EmulatorOwn);
        EmulatorManager manager = Manager(settings);
        EmulatorRequirement req = manager.GetRequirement("snes")!;
        string exe = Path.Combine(_root, "emulators", "retroarch", "retroarch.exe");

        LaunchContext own = manager.BuildContext(req, exe, Path.Combine(_root, "g.sfc"), [], 1, Pad);
        Assert.Null(own.Gamepad);
        Assert.False(own.ControlsCustomised);
        Assert.False(own.ControlsRestore);

        settings.SetControllerMode("snes", ControllerMode.Custom);
        LaunchContext custom = manager.BuildContext(req, exe, Path.Combine(_root, "g.sfc"), [], 1, Pad);
        Assert.Same(Pad, custom.Gamepad);
        Assert.True(custom.ControlsCustomised);
    }

    [Fact]
    public void RetroArch_binds_are_written_for_Custom_and_taken_out_again_for_the_emulators_own_controls()
    {
        AppSettings settings = new();
        EmulatorManager manager = Manager(settings);
        EmulatorRequirement req = manager.GetRequirement("snes")!;
        string dir = Path.Combine(_root, "emulators", "retroarch");
        EmulatorDefinition retroarch = EmulatorCatalog.RetroArch;
        string cfg = Path.Combine(dir, "retroarch.cfg");

        settings.SetControllerMode("snes", ControllerMode.Custom);
        retroarch.Configure!(manager.BuildContext(req, Path.Combine(dir, "retroarch.exe"), Path.Combine(_root, "g.sfc"), [], 1, Pad));
        string custom = File.ReadAllText(cfg);
        Assert.Contains("input_player1_b_btn", custom);
        Assert.Contains("input_autodetect_enable = \"false\"", custom);

        settings.SetControllerMode("snes", ControllerMode.EmulatorOwn);
        retroarch.Configure!(manager.BuildContext(req, Path.Combine(dir, "retroarch.exe"), Path.Combine(_root, "g.sfc"), [], 1, Pad));
        string own = File.ReadAllText(cfg);
        Assert.DoesNotContain("input_player1_", own);
        Assert.DoesNotContain("input_menu_toggle_", own);
        Assert.Contains("input_autodetect_enable = \"true\"", own);                  // RetroArch finds the pad itself
    }

    [Fact]
    public void The_first_launch_note_names_the_emulator_and_both_ways_to_fix_the_controls()
    {
        string text = ControllerModes.FirstLaunchText("PCSX2", "PlayStation 2");
        Assert.Contains("PCSX2's own controller settings", text);
        Assert.Contains("PlayStation 2", text);
        Assert.Contains("Custom", text);
    }

    [Fact]
    public void The_hint_is_remembered_per_platform_and_the_mode_survives_a_restart()
    {
        SettingsStore store = new(Path.Combine(_root, "settings.json"), Path.Combine(_root, "global.json"));
        AppSettings settings = store.Load();
        Assert.False(settings.ControllerHintSeen("snes"));
        settings.MarkControllerHintSeen("snes");
        settings.SetControllerMode("genesis", ControllerMode.Custom);
        store.Save(settings);

        AppSettings again = new SettingsStore(Path.Combine(_root, "settings.json"), Path.Combine(_root, "global.json")).Load();
        Assert.True(again.ControllerHintSeen("snes"));
        Assert.False(again.ControllerHintSeen("genesis"));
        Assert.Equal(ControllerMode.Custom, again.ControllerModeFor("genesis"));
    }

    [Fact]
    public void One_switch_sets_every_platform_RetroArch_plays_and_leaves_the_others_and_the_remaps_alone()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.North);   // a remap that must survive the switch
        settings.SetControllerMode("psx", ControllerMode.Custom);                         // DuckStation plays PlayStation: not RetroArch's
        EmulatorManager manager = Manager(settings);

        IReadOnlyList<string> retro = manager.RetroArchPlatforms();
        Assert.Contains("nes", retro);
        Assert.Contains("saturn", retro);
        Assert.Contains("c64", retro);
        Assert.DoesNotContain("psx", retro);                                              // played by DuckStation unless the player chose a core
        Assert.DoesNotContain("wii", retro);
        Assert.Equal((1, retro.Count), manager.RetroArchControlsCount());                 // only SNES counts: it was remapped, so it is Custom

        manager.SetRetroArchControls(ControllerMode.Custom);
        Assert.All(retro, p => Assert.Equal(ControllerMode.Custom, settings.ControllerModeFor(p)));
        Assert.Equal((retro.Count, retro.Count), manager.RetroArchControlsCount());
        Assert.Equal(ControllerMode.Custom, settings.ControllerModeFor("psx"));           // untouched (it was Custom already)

        manager.SetRetroArchControls(ControllerMode.EmulatorOwn);
        Assert.All(retro, p => Assert.Equal(ControllerMode.EmulatorOwn, settings.ControllerModeFor(p)));
        Assert.Equal((0, retro.Count), manager.RetroArchControlsCount());
        Assert.Equal(ControllerMode.Custom, settings.ControllerModeFor("psx"));           // still not touched
        Assert.Equal(PadControl.North, settings.ControllerChoice(Pad.Key, "snes", "a"));  // nothing was remapped or lost
    }

    [Fact]
    public void A_platform_the_player_moved_to_a_RetroArch_core_follows_the_switch()
    {
        AppSettings settings = new();
        EmulatorManager manager = Manager(settings);
        Assert.DoesNotContain("psx", manager.RetroArchPlatforms());
        settings.SetEmulatorForPlatform("psx", "retroarch/pcsx_rearmed_libretro");
        Assert.Contains("psx", manager.RetroArchPlatforms());
        manager.SetRetroArchControls(ControllerMode.Custom);
        Assert.Equal(ControllerMode.Custom, settings.ControllerModeFor("psx"));
    }
}
