using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for controller map.</summary>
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
        AppSettings settings = new();
        IReadOnlyDictionary<string, PadControl> controls = ControllerMap.For(settings, Pad, "snes");
        Assert.Equal(PadControl.East, controls["a"]);
        Assert.Equal(PadControl.South, controls["b"]);
        Assert.Equal(0, ControllerMap.Changed(settings, Pad, "snes"));
    }

    [Fact]
    public void A_platform_without_a_controller_of_its_own_has_the_generic_one()
    {
        Assert.False(PlatformControllers.HasOwn("dos"));
        Assert.Same(PlatformControllers.RetroPad, PlatformControllers.For("dos"));
        Assert.Equal("Atari 2600 joystick", PlatformControllers.For("atari-2600-plus").Name);   // an aliased platform has its controller
        Assert.Equal("SNES controller", PlatformControllers.For("super-nintendo").Name);   // by any of its names
    }

    [Fact]
    public void The_consoles_that_were_added_later_have_their_own_controllers_read_the_way_their_cores_read_a_pad()
    {
        // Slot ids are the RetroPad controls the core reads (see each core's documentation), so a remapped control reaches the right button.
        PlatformController C(string slug) => PlatformControllers.For(slug);
        ControllerSlot Slot(string slug, string id) => C(slug).Find(id)!;

        Assert.Equal("Amiga CD32 pad", C("amiga-cd32").Name);
        Assert.Equal(["Red", "Blue", "Green", "Yellow", "Rewind", "Forward", "Play"],
            new[] { "b", "a", "y", "x", "l", "r", "start" }.Select(id => Slot("amiga-cd32", id).Label));
        Assert.Equal(PadControl.South, Slot("amiga-cd32", "b").Default);   // Red is the fire button, as on a joystick

        Assert.Equal(["Left action button", "Right action button", "Top action button"],
            new[] { "b", "a", "y" }.Select(id => Slot("intellivision", id).Label));
        Assert.Equal(["Keypad Clear", "Keypad Enter", "Keypad 0", "Keypad 5"], new[] { "l2", "r2", "l3", "r3" }.Select(id => Slot("intellivision", id).Label));
        Assert.NotNull(C("intellivision").Find("rs_up"));                  // the right stick picks keypad keys
        Assert.NotNull(C("intellivision").Find("ls_up"));                  // the left stick is the 16-way disc

        Assert.Equal(["Button 1", "Button 2", "Button 3", "Button 4"], new[] { "a", "b", "x", "y" }.Select(id => Slot("vectrex", id).Label));

        Assert.Equal(["Action", "Move keyboard", "Show or hide keyboard", "Keyboard Enter"], new[] { "b", "y", "select", "start" }.Select(id => Slot("odyssey-2", id).Label));

        Assert.Equal(["A", "B", "Select", "Start"], new[] { "a", "b", "select", "start" }.Select(id => Slot("supervision", id).Label));

        Assert.Equal(["A", "B", "C", "Power", "Shake"], new[] { "a", "b", "r", "select", "l" }.Select(id => Slot("pokemini", id).Label));

        Assert.Equal(["Z", "X", "A", "S"], new[] { "b", "a", "y", "x" }.Select(id => Slot("philips-cd-i", id).Label));

        // Every one of their controls is something RetroArch can be told about.
        foreach (string? slug in new[] { "amiga-cd32", "intellivision", "vectrex", "pokemini", "philips-cd-i", "odyssey-2", "supervision", "sg1000", "sc3000", "odyssey" })
            Assert.All(C(slug).Slots, s => Assert.NotNull(PlatformControllers.RetroArchStem(PlatformControllers.RetroPadKey(s.Id))));
    }

    [Fact]
    public void Choices_are_kept_per_pad_and_platform_and_can_be_reset()
    {
        AppSettings settings = new();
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
        SettingsStore store = new(Path.Combine(_root, "settings.json"));
        AppSettings settings = store.Load();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "psx", "cross", PadControl.East);
        store.Save(settings);
        Assert.Equal(PadControl.East, store.Load().ControllerChoice(Pad.Key, "psx", "cross"));
    }

    [Fact]
    public void Every_platform_slot_has_a_name_and_every_pad_control_can_be_written_for_every_emulator()
    {
        foreach (string? platform in new[] { "nes", "snes", "gb", "gbc", "gba", "n64", "genesis", "psx", "ps2", "ps3", "atari2600" })
            foreach (ControllerSlot slot in PlatformControllers.For(platform).Slots)
                Assert.False(string.IsNullOrWhiteSpace(slot.Label), $"{platform}/{slot.Id}");
        foreach (PadControl control in PadControls.All)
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
        foreach (string? platform in new[] { "nes", "snes", "gb", "gbc", "gba", "n64", "genesis", "atari2600", "psx" })
            foreach (ControllerSlot slot in PlatformControllers.For(platform).Slots)
                Assert.NotNull(PlatformControllers.RetroArchStem(PlatformControllers.RetroPadKey(slot.Id)));
    }

    // ------------------------------------------------------------------ RetroArch

    [Fact]
    public void RetroArch_uses_the_standard_layout_until_the_player_changes_something()
    {
        AppSettings settings = new();
        string text = RetroArchControls.ProfileText(Pad, "snes", ControllerMap.For(settings, Pad, "snes"));
        Assert.Contains("input_a_btn = \"1\"", text);
        Assert.Contains("input_b_btn = \"0\"", text);
    }

    [Fact]
    public void RetroArch_gets_the_control_the_player_chose_for_the_platforms_button()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.RightTrigger);   // SNES A on the right trigger
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "b", PadControl.LeftShoulder);
        string text = RetroArchControls.ProfileText(Pad, "snes", ControllerMap.For(settings, Pad, "snes"));
        Assert.Contains("input_a_axis = \"+5\"", text);
        Assert.Contains("input_b_btn = \"9\"", text);
        Assert.DoesNotContain("input_a_btn", text);
        Assert.Contains("input_x_btn = \"3\"", text);   // the rest is as before
    }

    [Fact]
    public void RetroArch_maps_the_N64s_A_button_and_C_buttons_to_the_right_retropad_controls()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "n64", "b", PadControl.North);          // N64 A
        settings.SetControllerChoice(Pad.Key, Pad.Name, "n64", "rs_up", PadControl.DPadUp);     // C-up on the d-pad
        string text = RetroArchControls.ProfileText(Pad, "n64", ControllerMap.For(settings, Pad, "n64"));
        Assert.Contains("input_b_btn = \"3\"", text);
        Assert.Contains("input_r_y_minus_btn = \"11\"", text);
    }

    [Fact]
    public void RetroArch_writes_the_players_profile_when_a_game_starts()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "snes", "a", PadControl.North);
        LaunchContext ctx = Context("snes", settings);
        string path = Path.Combine(ctx.InstallDir, "retroarch.cfg");
        FlatCfg cfg = new(path);
        RetroArchControls.Apply(ctx, cfg);
        cfg.Save();
        Assert.Contains("input_player1_a_btn = \"3\"", File.ReadAllText(path));
    }

    [Fact]
    public void Beetle_Saturn_reads_the_3D_pad_only_when_the_player_turned_it_on_and_other_launches_take_it_out_again()
    {
        LaunchContext Launch(string core, bool on) => new()
        {
            RomPath = Path.Combine(_root, "game.bin"), InstallDir = Path.Combine(_root, "emu"), ExePath = Path.Combine(_root, "emu", "emu.exe"),
            PlatformSlug = "saturn", BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows, Gamepad = Pad,
            CorePath = Path.Combine(_root, "emu", "cores", core + ".dll"),
            Toggles = on ? new HashSet<string> { PlatformControllers.Saturn3DPadToggle } : new HashSet<string>(),
        };
        string path = Path.Combine(_root, "emu", "retroarch.cfg");
        string Run(string core, bool on)
        {
            FlatCfg cfg = new(path);
            RetroArchControls.ApplyDevice(Launch(core, on), cfg);
            cfg.Save();
            return File.ReadAllText(path);
        }
        Assert.DoesNotContain("input_libretro_device_p1", Run("mednafen_saturn_libretro", false));
        Assert.Contains("input_libretro_device_p1 = \"261\"", Run("mednafen_saturn_libretro", true));
        Assert.DoesNotContain("input_libretro_device_p1", Run("kronos_libretro", true));     // another core: 261 means nothing to it
        Assert.Contains("input_libretro_device_p1 = \"261\"", Run("mednafen_saturn_libretro", true));
        Assert.DoesNotContain("input_libretro_device_p1", Run("mednafen_saturn_libretro", false));
    }

    [Fact]
    public void The_Saturn_stick_and_mode_switch_follow_the_players_choices_like_any_other_control()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "saturn", "ls_up", PadControl.DPadUp);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "saturn", "select", PadControl.North);
        string text = RetroArchControls.ProfileText(Pad, "saturn", ControllerMap.For(settings, Pad, "saturn"));
        Assert.Contains("input_l_y_minus_btn = \"11\"", text);
        Assert.Contains("input_select_btn = \"3\"", text);
    }

    // ------------------------------------------------------------------ RPCS3

    [Fact]
    public void RPCS3_gets_the_players_choice_and_the_default_for_the_rest()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "ps3", "cross", PadControl.East);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "ps3", "r2", PadControl.RightShoulder);
        string text = Rpcs3Controls.ProfileText(Pad, ControllerMap.For(settings, Pad, "ps3"));
        Assert.Contains("    Cross: East", text);
        Assert.Contains("    R2: RB", text);
        Assert.Contains("    Circle: East", text);   // unchanged
        Assert.Contains("    Square: West", text);
    }

    // ------------------------------------------------------------------ DuckStation

    [Fact]
    public void DuckStation_gets_only_the_controls_the_player_changed_and_leaves_their_own_setup_alone()
    {
        string path = Path.Combine(_root, "settings.ini");
        File.WriteAllText(path, "[Pad1]\nCross = SDL-0/A\nCircle = SDL-0/B\n");
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "psx", "cross", PadControl.East);
        IniFile ini = new(path);
        DuckStationControls.ApplyChoices(ini, Context("psx", settings));
        Assert.Equal("SDL-0/B", ini.Get("Pad1", "Cross"));      // Cross is now the right button
        Assert.Equal("SDL-0/B", ini.Get("Pad1", "Circle"));     // not touched
    }

    [Fact]
    public void DuckStation_is_left_alone_when_nothing_was_changed()
    {
        string path = Path.Combine(_root, "settings.ini");
        File.WriteAllText(path, "[Pad1]\nCross = SDL-0/X\n");
        IniFile ini = new(path);
        DuckStationControls.ApplyChoices(ini, Context("psx", new AppSettings()));
        Assert.Equal("SDL-0/X", ini.Get("Pad1", "Cross"));
    }

    // ------------------------------------------------------------------ the other emulators

    private LaunchContext Restoring(string platform, AppSettings settings) => new()
    {
        RomPath = Path.Combine(_root, "game.bin"), InstallDir = Path.Combine(_root, "emu"), ExePath = Path.Combine(_root, "emu", "emu.exe"),
        PlatformSlug = platform, BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows, Gamepad = Pad,
        Controls = ControllerMap.For(settings, Pad, platform), ControlsRestore = true,
    };

    private string Read(LaunchContext ctx, string relative) => File.ReadAllText(Path.Combine(ctx.InstallDir, relative));

    [Fact]
    public void Dolphin_gets_the_GameCube_controls_the_player_changed_and_the_standard_rest()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "ngc", "a", PadControl.North);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "ngc", "l", PadControl.LeftShoulder);
        LaunchContext ctx = Context("ngc", settings);
        DolphinControls.Apply(ctx);
        string text = Read(ctx, Path.Combine("User", "Config", "GCPadNew.ini"));
        Assert.Contains("Buttons/A = `Button Y`", text);
        Assert.Contains("Triggers/L = `Shoulder L`", text);
        Assert.Contains("Triggers/L-Analog = `Shoulder L`", text);   // both of the trigger's controls follow
        Assert.Contains("Buttons/B = `Button X`", text);
    }

    [Fact]
    public void Dolphin_gets_the_Wii_Remote_controls_the_player_changed_and_the_GameCube_pad_is_left_alone()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "wii", "b", PadControl.East);       // the Remote's trigger on the east button only
        settings.SetControllerChoice(Pad.Key, Pad.Name, "wii", "c", PadControl.LeftTrigger);
        LaunchContext ctx = Context("wii", settings);
        DolphinControls.Apply(ctx);
        DolphinControls.ApplyWiimote(ctx);
        string wii = Read(ctx, Path.Combine("User", "Config", "WiimoteNew.ini"));
        Assert.Contains("Buttons/B = `Button B`", wii);
        Assert.Contains("Nunchuk/Buttons/C = `Trigger L`", wii);
        Assert.Contains("Buttons/A = `Button A`", wii);
        Assert.DoesNotContain("Trigger L`", Read(ctx, Path.Combine("User", "Config", "GCPadNew.ini")).Replace("Triggers/L = `Trigger L`", "").Replace("Triggers/L-Analog = `Trigger L`", ""));
    }

    [Fact]
    public void Azahar_gets_a_button_moved_to_another_control_and_a_stick_moved_to_the_other_stick()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "3ds", "zl", PadControl.LeftShoulder);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "3ds", "a", PadControl.RightTrigger);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "3ds", "ls_left", PadControl.RightStickLeft);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "3ds", "ls_up", PadControl.RightStickUp);
        Dictionary<string, string> choices = AzaharControls.Choices(Context("3ds", settings)).ToDictionary(c => c.Key, c => c.Value);
        Assert.Equal("api:controller,button:9,engine:sdl,maptype:all", choices["button_zl"]);
        Assert.Equal("api:controller,axis:5,direction:+,engine:sdl,maptype:all,threshold:0.500000", choices["button_a"]);
        Assert.Equal("api:controller,axis_x:2,axis_y:3,deadzone:0.100000,engine:sdl,maptype:all", choices["circle_pad"]);
        Assert.DoesNotContain("c_stick", choices.Keys);
        Assert.Empty(AzaharControls.Choices(Context("3ds", new AppSettings())));
    }

    [Fact]
    public void PCSX2_gets_the_players_choice_in_place_of_the_pads_old_binding_and_keeps_the_keyboard()
    {
        string path = Path.Combine(_root, "PCSX2.ini");
        File.WriteAllText(path, "[Pad1]\nCross = SDL-0/A\nCross = SDL-1/A\nCross = Keyboard/X\nCircle = SDL-0/B\n");
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "ps2", "cross", PadControl.East);
        IniFile ini = new(path);
        DuckStationControls.ApplyChoices(ini, Context("ps2", settings), "ps2");
        ini.Save();
        string text = File.ReadAllText(path);
        Assert.DoesNotContain("SDL-0/A", text);
        Assert.DoesNotContain("SDL-1/A", text);
        Assert.Contains("Cross = SDL-0/B", text);
        Assert.Contains("Cross = SDL-1/B", text);
        Assert.Contains("Cross = Keyboard/X", text);
        Assert.Contains("Circle = SDL-0/B", text);   // untouched
    }

    [Fact]
    public void When_every_choice_has_been_reset_since_the_last_game_the_defaults_are_written_back()
    {
        string path = Path.Combine(_root, "settings.ini");
        File.WriteAllText(path, "[Pad1]\nCross = SDL-0/B\nCross = SDL-1/B\n");
        IniFile ini = new(path);
        DuckStationControls.ApplyChoices(ini, Restoring("psx", new AppSettings()));
        ini.Save();
        string text = File.ReadAllText(path);
        Assert.Contains("Cross = SDL-0/A", text);
        Assert.DoesNotContain("Cross = SDL-0/B", text);
    }

    [Fact]
    public void melonDS_gets_the_players_choice_for_buttons_it_can_bind_and_ignores_the_rest()
    {
        AppSettings settings = new();
        settings.SetControllerChoice(Pad.Key, Pad.Name, "nds", "a", PadControl.South);
        settings.SetControllerChoice(Pad.Key, Pad.Name, "nds", "b", PadControl.RightTrigger);   // a trigger: melonDS can't
        IReadOnlyDictionary<string, int> buttons = MelonDsControls.Buttons(Pad, EmulatorHost.Windows, ControllerMap.For(settings, Pad, "nds"));
        Assert.Equal(0, buttons["A"]);       // south is button 0 on an Xbox-style pad
        Assert.Equal(0, buttons["B"]);       // unchanged: B stays on the south button (the trigger is ignored)
        Assert.Equal(2, buttons["Y"]);
    }

    [Theory]
    [InlineData("retroarch", true)] [InlineData("dolphin", true)] [InlineData("azahar", true)] [InlineData("melonds", true)]
    [InlineData("pcsx2", true)] [InlineData("duckstation", true)] [InlineData("rpcs3", true)]
    [InlineData("xemu", true)] [InlineData("ppsspp", true)] [InlineData("xenia", true)] [InlineData("cemu", true)]
    public void The_screen_knows_which_emulators_use_the_choices(string emulator, bool uses) => Assert.Equal(uses, ControllerSupport.Uses(emulator));

    [Fact]
    public void Every_new_platform_slot_can_be_written_for_every_emulator_that_uses_it()
    {
        foreach (string? platform in new[] { "ngc", "wii", "nds", "3ds" })
            foreach (ControllerSlot slot in PlatformControllers.For(platform).Slots)
                Assert.False(string.IsNullOrWhiteSpace(slot.Label), $"{platform}/{slot.Id}");
        // no two controls of a controller are drawn in the same place
        foreach (string? platform in new[] { "nes", "snes", "n64", "genesis", "psx", "ngc", "wii", "nds", "3ds" })
        {
            IReadOnlyList<ControllerSlot> slots = PlatformControllers.For(platform).Slots;
            Assert.Equal(slots.Count, slots.Select(s => s.Default).Distinct().Count());
        }
    }

    [Fact]
    public void Defaults_put_each_platform_control_where_it_sits_on_the_pad_whatever_the_pad_has_printed_on_it()
    {
        // an Xbox pad's A is at the bottom and its B at the right, however the player's pad is labelled
        IReadOnlyDictionary<string, PadControl> xbox = ControllerMap.For(new AppSettings(), Pad, "xbox360");
        Assert.Equal(PadControl.South, xbox["xa"]);
        Assert.Equal(PadControl.East, xbox["xb"]);
        Assert.Equal(PadControl.West, xbox["xx"]);
        Assert.Equal(PadControl.North, xbox["xy"]);
        // a Nintendo pad's A is at the right and its B at the bottom
        IReadOnlyDictionary<string, PadControl> snes = ControllerMap.For(new AppSettings(), Pad, "snes");
        Assert.Equal(PadControl.East, snes["a"]);
        Assert.Equal(PadControl.South, snes["b"]);
    }
}
