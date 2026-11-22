using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for melonDS Dolphin fix.</summary>
public sealed class MelonDsDolphinFixTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-mdf-" + Guid.NewGuid().ToString("N"));
    public MelonDsDolphinFixTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string platform, GamepadInfo? pad = null, EmulatorHost? host = null, string rom = "Game.nds")
    {
        string install = Path.Combine(_root, "emu");
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = Path.Combine(_root, rom), InstallDir = install, ExePath = Path.Combine(install, "x.exe"), PlatformSlug = platform,
            RomId = 230, BiosFiles = [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows, Gamepad = pad,
        };
    }


    [Fact]
    public void melonDS_is_told_which_joystick_the_pad_in_use_is_because_flight_sticks_and_other_pads_come_first()
    {
        // an 8BitDo that is the second joystick, with a PS4 pad before it (SDL lists every joystick, not just the pads)
        LaunchContext ctx = Context("nds", new GamepadInfo("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106, JoystickIndex: 1));
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);
        Assert.Equal("1", new IniFile(Path.Combine(ctx.InstallDir, "melonDS.toml")).Get("Instance0", "JoystickID"));
    }

    [Fact]
    public void melonDS_uses_the_first_joystick_when_the_place_of_the_pad_is_not_known()
    {
        LaunchContext ctx = Context("nds", new GamepadInfo("Pad", GamepadFamily.Xbox));
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);
        Assert.Equal("0", new IniFile(Path.Combine(ctx.InstallDir, "melonDS.toml")).Get("Instance0", "JoystickID"));
    }
    [Fact]
    public void melonDS_gets_every_ds_button_assigned_from_the_controller_in_use()
    {
        LaunchContext ctx = Context("nds", new GamepadInfo("Wireless Controller", GamepadFamily.PlayStation));
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);

        IniFile ini = new(Path.Combine(ctx.InstallDir, "melonDS.toml"));
        foreach (string? b in new[] { "A", "B", "X", "Y", "L", "R", "Select", "Start", "Up", "Down", "Left", "Right" })
            Assert.NotEqual("-1", Assert.IsType<string>(ini.Get("Instance0.Joystick", b)));
        // read from melonDS's own input dialog (which counts from 1) with a DualShock 4 on USB
        Assert.Equal("1", ini.Get("Instance0.Joystick", "A"));      // Circle is the east button
        Assert.Equal("0", ini.Get("Instance0.Joystick", "B"));      // Cross, south
        Assert.Equal("3", ini.Get("Instance0.Joystick", "X"));
        Assert.Equal("2", ini.Get("Instance0.Joystick", "Y"));
        Assert.Equal("9", ini.Get("Instance0.Joystick", "L"));
        Assert.Equal("10", ini.Get("Instance0.Joystick", "R"));
        Assert.Equal("4", ini.Get("Instance0.Joystick", "Select"));
        Assert.Equal("6", ini.Get("Instance0.Joystick", "Start"));
        Assert.Equal("11", ini.Get("Instance0.Joystick", "Up"));    // the D-pad is four buttons on this pad
        Assert.Equal("12", ini.Get("Instance0.Joystick", "Down"));
        Assert.Equal("13", ini.Get("Instance0.Joystick", "Left"));
        Assert.Equal("14", ini.Get("Instance0.Joystick", "Right"));
    }

    [Fact]
    public void An_xbox_pad_uses_its_own_button_numbers_and_a_hat_for_the_dpad()
    {
        LaunchContext ctx = Context("nds", new GamepadInfo("Xbox Controller", GamepadFamily.Xbox));
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);
        IniFile ini = new(Path.Combine(ctx.InstallDir, "melonDS.toml"));
        Assert.Equal("1", ini.Get("Instance0.Joystick", "A"));
        Assert.Equal("0", ini.Get("Instance0.Joystick", "B"));
        Assert.Equal("257", ini.Get("Instance0.Joystick", "Up"));
    }

    [Fact]
    public void Without_a_controller_melonDS_settings_are_left_alone()
    {
        LaunchContext ctx = Context("nds");
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);
        Assert.Null(new IniFile(Path.Combine(ctx.InstallDir, "melonDS.toml")).Get("Instance0.Joystick", "A"));
    }

    [Theory]
    [InlineData("SSXE69", "USA")]
    [InlineData("GALP01", "EUR")]
    [InlineData("GM4J01", "JAP")]
    public void A_gamecube_save_is_where_dolphin_really_keeps_it_with_the_region_added_to_the_card_name(string id, string region)
    {
        string rom = Path.Combine(_root, "Game.iso");
        byte[] bytes = new byte[0x100];
        System.Text.Encoding.ASCII.GetBytes(id).CopyTo(bytes, 0);
        File.WriteAllBytes(rom, bytes);
        LaunchContext ctx = Context("ngc", rom: "Game.iso");

        SaveItem item = Assert.Single(DolphinSaves.Items(ctx));
        Assert.Equal(Path.Combine(ctx.InstallDir, "User", "GC", $"romm-230.{region}.raw"), item.LocalPath);

        IniFile ini = new(Path.Combine(_root, "d.ini"));
        DolphinSaves.Configure(ctx, ini);
        Assert.EndsWith("romm-230.raw", ini.Get("Core", "MemcardAPath"));    // Dolphin adds the region itself
    }

    [Fact]
    public void An_existing_card_is_found_whatever_region_dolphin_named_it_for()
    {
        string gc = Path.Combine(_root, "emu", "User", "GC");
        Directory.CreateDirectory(gc);
        File.WriteAllText(Path.Combine(gc, "romm-230.USA.raw"), "x");
        LaunchContext ctx = Context("ngc");   // no readable disc
        Assert.Equal(Path.Combine(gc, "romm-230.USA.raw"), DolphinSaves.Items(ctx).Single().LocalPath);
    }

    [Fact]
    public void The_ds_user_gets_the_players_name_unless_it_was_changed()
    {
        LaunchContext ctx = Context("nds");
        IniFile ini = new(Path.Combine(ctx.InstallDir, "melonDS.toml"));
        ini.Set("Instance0.Firmware", "Username", "\"melonDS\"");
        LaunchContext named = new() { RomPath = ctx.RomPath, InstallDir = ctx.InstallDir, ExePath = ctx.ExePath, PlatformSlug = "nds", RomId = 1, BiosFiles = [], Paths = ctx.Paths, PlayerName = "Steve" };
        MelonDsControls.ApplyUserName(named, ini);
        Assert.Equal("\"Steve\"", ini.Get("Instance0.Firmware", "Username"));

        ini.Set("Instance0.Firmware", "Username", "\"Mine\"");
        MelonDsControls.ApplyUserName(named, ini);
        Assert.Equal("\"Mine\"", ini.Get("Instance0.Firmware", "Username"));
    }

    [Fact]
    public void melonDS_is_told_to_use_the_name_because_without_that_its_built_in_firmware_says_melonDS()
    {
        LaunchContext ctx = Context("nds");
        LaunchContext named = new() { RomPath = ctx.RomPath, InstallDir = ctx.InstallDir, ExePath = ctx.ExePath, PlatformSlug = "nds", RomId = 1, BiosFiles = [], Paths = ctx.Paths, PlayerName = "ijacks" };

        IniFile fresh = new(Path.Combine(ctx.InstallDir, "melonDS.toml"));
        MelonDsControls.ApplyUserName(named, fresh);
        Assert.Equal("true", fresh.Get("Instance0.Firmware", "OverrideSettings"));

        // a file from an earlier launch has the name but not the override (which is how it went wrong)
        IniFile old = new(Path.Combine(_root, "old.toml"));
        old.Set("Instance0.Firmware", "Username", "\"ijacks\"");
        MelonDsControls.ApplyUserName(named, old);
        Assert.Equal("true", old.Get("Instance0.Firmware", "OverrideSettings"));

        IniFile theirs = new(Path.Combine(_root, "theirs.toml"));
        theirs.Set("Instance0.Firmware", "Username", "\"Mine\"");
        MelonDsControls.ApplyUserName(named, theirs);
        Assert.Null(theirs.Get("Instance0.Firmware", "OverrideSettings"));
    }

    [Fact]
    public void A_long_or_unusual_name_is_made_to_fit_the_ds_profile()
    {
        Assert.Equal("Steve Jack", MelonDsControls.UserName("Steve Jackson"));
        Assert.Equal("Jos", MelonDsControls.UserName("José!"));
        Assert.Equal("", MelonDsControls.UserName(null));
    }
}
