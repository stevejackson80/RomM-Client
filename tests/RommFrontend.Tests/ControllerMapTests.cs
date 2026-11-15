using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class ControllerMapTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-map-" + Guid.NewGuid().ToString("N"));

    public ControllerMapTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static readonly GamepadInfo Pad = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106);

    private LaunchContext Context(string platform, AppSettings settings, EmulatorHost? host = null) => new()
    {
        RomPath = Path.Combine(_root, "game.bin"), InstallDir = Path.Combine(_root, "emu"), ExePath = Path.Combine(_root, "emu", "emu.exe"),
        PlatformSlug = platform, BiosFiles = [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows, Gamepad = Pad,
        Controls = ControllerMap.For(settings, Pad, platform), ControlsCustomised = ControllerMap.Changed(settings, Pad, platform) > 0,
    };

    // ------------------------------------------------------------------ the model

    [Fact]
    public void A_pad_is_identified_by_its_usb_ids_and_by_name_when_it_has_none()
    {
        Assert.Equal("2dc8:3106", Pad.Key);
        Assert.Equal("Some Pad", new GamepadInfo("Some Pad", GamepadFamily.Other).Key);
    }

    [Fact]
    public void With_no_choice_every_control_is_its_default()
    {
        var settings = new AppSettings();
        var controls = ControllerMap.For(settings, Pad, "snes");
        Assert.Equal(PadControl.East, controls["a"]);
        Assert.Equal(PadControl.South, controls["b"]);
        Assert.Equal(0, ControllerMap.Changed(settings, Pad, "snes"));
    }

    [Fact]
    public void A_platform_without_a_controller_of_its_own_has_the_generic_one()
    {
        Assert.False(PlatformControllers.HasOwn("atari2600"));
        Assert.Same(PlatformControllers.RetroPad, PlatformControllers.For("atari2600"));
        Assert.Equal("SNES controller", PlatformControllers.For("super-nintendo").Name);   // by any of its names
    }

    [Fact]
    public void Choices_are_kept_per_pad_and_platform_and_can_be_reset()
    {
        var settings = new AppSettings();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.South);
        Assert.Equal(PadControl.South, ControllerMap.For(settings, Pad, "snes")["a"]);
        Assert.Equal(PadControl.East, ControllerMap.For(settings, Pad, "nes")["a"]);                                // another platform: untouched
        Assert.Equal(PadControl.East, ControllerMap.For(settings, new GamepadInfo("Other", GamepadFamily.Other, 1, 2), "snes")["a"]);   // another pad: untouched
        Assert.Equal(1, ControllerMap.Changed(settings, Pad, "snes"));
        Assert.Equal(Pad.Name, settings.KnownControllers[Pad.Key]);

        settings.ClearControllerChoices(Pad.Key, "snes");
        Assert.Equal(0, ControllerMap.Changed(settings, Pad, "snes"));
    }

    [Fact]
    public void Choices_survive_being_saved_and_loaded()
    {
        var store = new SettingsStore(Path.Combine(_root, "settings.json"));
        var settings = store.Load();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "psx", "cross", PadControl.East);
        store.Save(settings);
        Assert.Equal(PadControl.East, store.Load().ControllerChoice(Pad.Key, "psx", "cross"));
    }

    [Fact]
    public void Every_platform_slot_has_a_name_and_every_pad_control_can_be_written_for_every_emulator()
    {
        foreach (var platform in new[] { "nes", "snes", "gb", "gbc", "gba", "n64", "genesis", "psx", "ps2", "ps3", "atari2600" })
            foreach (var slot in PlatformControllers.For(platform).Slots)
                Assert.False(string.IsNullOrWhiteSpace(slot.Label), $"{platform}/{slot.Id}");
        foreach (var control in PadControls.All)
        {
            Assert.False(string.IsNullOrEmpty(control.Label()));
            Assert.False(string.IsNullOrEmpty(control.DuckStation()));
            Assert.False(string.IsNullOrEmpty(control.Rpcs3()));
            Assert.Contains(control.RetroArch().Kind, new[] { "btn", "axis" });
        }
    }

    [Fact]
    public void Every_slot_of_a_retro_platform_is_a_control_RetroArch_has_a_key_for()
    {
        foreach (var platform in new[] { "nes", "snes", "gb", "gbc", "gba", "n64", "genesis", "atari2600", "psx" })
            foreach (var slot in PlatformControllers.For(platform).Slots)
                Assert.NotNull(PlatformControllers.RetroArchStem(PlatformControllers.RetroPadKey(slot.Id)));
    }

    // ------------------------------------------------------------------ RetroArch

    [Fact]
    public void RetroArch_uses_the_standard_layout_until_the_player_changes_something()
    {
        var settings = new AppSettings();
        var text = RetroArchControls.ProfileText(Pad, "snes", ControllerMap.For(settings, Pad, "snes"));
        Assert.Contains("input_a_btn = \"1\"", text);
        Assert.Contains("input_b_btn = \"0\"", text);
    }

    [Fact]
    public void RetroArch_gets_the_control_the_player_chose_for_the_platforms_button()
    {
        var settings = new AppSettings();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.RightTrigger);   // SNES A on the right trigger
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "b", PadControl.LeftShoulder);
        var text = RetroArchControls.ProfileText(Pad, "snes", ControllerMap.For(settings, Pad, "snes"));
        Assert.Contains("input_a_axis = \"+5\"", text);
        Assert.Contains("input_b_btn = \"9\"", text);
        Assert.DoesNotContain("input_a_btn", text);
        Assert.Contains("input_x_btn = \"3\"", text);   // the rest is as before
    }

    [Fact]
    public void RetroArch_maps_the_N64s_A_button_and_C_buttons_to_the_right_retropad_controls()
    {
        var settings = new AppSettings();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "n64", "b", PadControl.North);          // N64 A
        settings.SetControllerChoice(Pad.Key, Pad.Name, "n64", "rs_up", PadControl.DPadUp);     // C-up on the d-pad
        var text = RetroArchControls.ProfileText(Pad, "n64", ControllerMap.For(settings, Pad, "n64"));
        Assert.Contains("input_b_btn = \"3\"", text);
        Assert.Contains("input_r_y_minus_btn = \"11\"", text);
    }

    [Fact]
    public void RetroArch_writes_the_players_profile_when_a_game_starts()
    {
        var settings = new AppSettings();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.North);
        var ctx = Context("snes", settings);
        RetroArchControls.Apply(ctx);
        Assert.Contains("input_a_btn = \"3\"", File.ReadAllText(RetroArchControls.ProfilePath(ctx)));
    }

    // ------------------------------------------------------------------ RPCS3

    [Fact]
    public void RPCS3_gets_the_players_choice_and_the_default_for_the_rest()
    {
        var settings = new AppSettings();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "ps3", "cross", PadControl.East);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "ps3", "r2", PadControl.RightShoulder);
        var text = Rpcs3Controls.ProfileText(Pad, ControllerMap.For(settings, Pad, "ps3"));
        Assert.Contains("    Cross: East", text);
        Assert.Contains("    R2: RB", text);
        Assert.Contains("    Circle: East", text);   // unchanged
        Assert.Contains("    Square: West", text);
    }

    // ------------------------------------------------------------------ DuckStation

    [Fact]
    public void DuckStation_gets_only_the_controls_the_player_changed_and_leaves_their_own_setup_alone()
    {
        var path = Path.Combine(_root, "settings.ini");
        File.WriteAllText(path, "[Pad1]\nCross = SDL-0/A\nCircle = SDL-0/B\n");
        var settings = new AppSettings();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "psx", "cross", PadControl.East);
        var ini = new IniFile(path);
        DuckStationControls.ApplyChoices(ini, Context("psx", settings));
        Assert.Equal("SDL-0/B", ini.Get("Pad1", "Cross"));      // Cross is now the right button
        Assert.Equal("SDL-0/B", ini.Get("Pad1", "Circle"));     // not touched
    }

    [Fact]
    public void DuckStation_is_left_alone_when_nothing_was_changed()
    {
        var path = Path.Combine(_root, "settings.ini");
        File.WriteAllText(path, "[Pad1]\nCross = SDL-0/X\n");
        var ini = new IniFile(path);
        DuckStationControls.ApplyChoices(ini, Context("psx", new AppSettings()));
        Assert.Equal("SDL-0/X", ini.Get("Pad1", "Cross"));
    }
}
