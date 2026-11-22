using System.Net;
using System.Text;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for Dolphin.</summary>
public sealed class DolphinTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-dolphin-" + Guid.NewGuid().ToString("N"));

    public DolphinTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private const string Feed = """
        {"shortrev":"2609b","artifacts":[
          {"system":"macOS","url":"https://dl.example/releases/2609b/dolphin-2609b-universal.dmg"},
          {"system":"Linux x64 (AppImage)","url":"https://dl.example/releases/2609b/dolphin-2609b-x64.AppImage"},
          {"system":"Linux x86_64 (Flatpak)","url":"https://dl.example/releases/2609b/dolphin-2609b-x86_64.flatpak"},
          {"system":"Linux arm64 (AppImage)","url":"https://dl.example/releases/2609b/dolphin-2609b-arm64.AppImage"},
          {"system":"Windows arm64","url":"https://dl.example/releases/2609b/dolphin-2609b-arm64.7z"},
          {"system":"Windows x64","url":"https://dl.example/releases/2609b/dolphin-2609b-x64.7z"}]}
        """;

    /// <summary>A web handler that answers every request with a fixed release feed.</summary>
    private sealed class FeedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Feed, Encoding.UTF8, "application/json") });
    }

    [Fact]
    public async Task One_feed_gives_the_windows_build_or_the_linux_appimage_for_the_system_asked_about()
    {
        using (HttpClient http = new(new FeedHandler()))
        {
            EmulatorDefinition dolphin = EmulatorCatalog.ById("dolphin")!;

            (string? windowsUrl, string? windowsName) = await dolphin.SourceFor(EmulatorHost.Windows).ResolveAsync(http, default);
            (string? linuxUrl, string? linuxName) = await dolphin.SourceFor(EmulatorHost.Linux).ResolveAsync(http, default);

            Assert.Equal("dolphin-2609b-x64.7z", windowsName);      // not the arm64 or macOS build
            Assert.Equal("dolphin-2609b-x64.AppImage", linuxName);   // not the arm64 AppImage or the Flatpak
            Assert.EndsWith("x64.7z", windowsUrl);
            Assert.EndsWith("x64.AppImage", linuxUrl);
        }
    }

    [Fact]
    public void Dolphin_is_an_unpacked_appimage_on_linux_that_keeps_its_user_folder_in_the_install()
    {
        EmulatorDefinition dolphin = EmulatorCatalog.ById("dolphin")!;
        Assert.Equal("Dolphin.exe", dolphin.ExeNameFor(EmulatorHost.Windows));
        Assert.Equal("AppRun", dolphin.ExeNameFor(EmulatorHost.Linux));
        Assert.Contains(dolphin.Linux!.DataLinks!, l => l.Base == XdgBase.Config && l.Name == "dolphin-emu" && l.Target == "User/Config");
        Assert.Contains(dolphin.Linux.DataLinks!, l => l.Base == XdgBase.Data && l.Name == "dolphin-emu" && l.Target == "User");
        Assert.Equal("dolphin", EmulatorCatalog.ForPlatform("ngc", null, EmulatorHost.Linux)?.Id);
        Assert.Equal("dolphin", EmulatorCatalog.ForPlatform("wii", null, EmulatorHost.Linux)?.Id);
    }

    [Theory]
    [InlineData(false, GamepadFamily.Xbox, "Xbox Series X Controller", "XInput/0/Gamepad")]          // Windows: Xbox pads through XInput
    [InlineData(false, GamepadFamily.PlayStation, "DualSense Wireless Controller", "SDL/0/DualSense Wireless Controller")]
    [InlineData(false, GamepadFamily.Other, "8BitDo Pro 2", "SDL/0/8BitDo Pro 2")]
    [InlineData(true, GamepadFamily.Xbox, "Xbox 360 Controller", "SDL/0/Xbox 360 Controller")]          // Linux: always SDL, by name
    [InlineData(true, GamepadFamily.PlayStation, "PS5 Controller", "SDL/0/PS5 Controller")]
    public void The_pad_is_named_the_way_dolphin_reads_it(bool linux, GamepadFamily family, string name, string expected)
    {
        Assert.Equal(expected, DolphinControls.DeviceFor(new GamepadInfo(name, family), linux ? EmulatorHost.Linux : EmulatorHost.Windows));
    }

    private LaunchContext Context(GamepadInfo? pad, EmulatorHost host, string platform = "ngc", string? rom = null, int romId = 0)
    {
        AppPaths paths = new(_root);
        return new LaunchContext
        {
            RomPath = rom ?? Path.Combine(_root, "game.iso"), InstallDir = Path.Combine(_root, "dolphin"), ExePath = Path.Combine(_root, "dolphin", "Dolphin.exe"),
            PlatformSlug = platform, BiosFiles = [], Paths = paths, Host = host, Gamepad = pad, RomId = romId,
        };
    }

    [Fact]
    public void Gamecube_pad_one_is_mapped_to_the_connected_controller_with_dolphins_own_bindings()
    {
        LaunchContext ctx = Context(new GamepadInfo("Xbox Series X Controller", GamepadFamily.Xbox), EmulatorHost.Windows);
        EmulatorCatalog.ById("dolphin")!.Configure!(ctx);

        IniFile ini = new(Path.Combine(ctx.InstallDir, "User", "Config", "GCPadNew.ini"));
        Assert.Equal("XInput/0/Gamepad", ini.Get("GCPad1", "Device"));
        Assert.Equal("`Button A`", ini.Get("GCPad1", "Buttons/A"));
        Assert.Equal("`Shoulder R`", ini.Get("GCPad1", "Buttons/Z"));
        Assert.Equal("`Left Y+`", ini.Get("GCPad1", "Main Stick/Up"));
        Assert.Equal("`Pad N`", ini.Get("GCPad1", "D-Pad/Up"));
        Assert.Equal("`Trigger L`", ini.Get("GCPad1", "Triggers/L-Analog"));

        // the general settings are still written
        IniFile general = new(Path.Combine(ctx.InstallDir, "User", "Config", "Dolphin.ini"));
        Assert.Equal("True", general.Get("Display", "Fullscreen"));
    }

    [Fact]
    public void With_no_controller_connected_an_existing_pad_mapping_is_left_alone()
    {
        LaunchContext first = Context(new GamepadInfo("PS5 Controller", GamepadFamily.PlayStation), EmulatorHost.Linux);
        EmulatorCatalog.ById("dolphin")!.Configure!(first);

        LaunchContext later = Context(null, EmulatorHost.Linux);
        EmulatorCatalog.ById("dolphin")!.Configure!(later);

        IniFile ini = new(Path.Combine(later.InstallDir, "User", "Config", "GCPadNew.ini"));
        Assert.Equal("SDL/0/PS5 Controller", ini.Get("GCPad1", "Device"));
    }

    // ------------------------------------------------------------------ saves

    private string Disc(string name, int offset, string id, byte[]? magic = null)
    {
        byte[] bytes = new byte[offset + 0x100];
        magic?.CopyTo(bytes, 0);
        Encoding.ASCII.GetBytes(id).CopyTo(bytes, offset);
        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void The_game_id_is_read_from_wherever_each_disc_format_keeps_it()
    {
        Assert.Equal("RMGE", DolphinSaves.GameId(Disc("game.iso", 0, "RMGE01")));
        Assert.Equal("GALE", DolphinSaves.GameId(Disc("gc.gcm", 0, "GALE01")));
        Assert.Equal("SOUP", DolphinSaves.GameId(Disc("game.wbfs", 0x200, "SOUP01", Encoding.ASCII.GetBytes("WBFS"))));
        Assert.Equal("R3DE", DolphinSaves.GameId(Disc("game.rvz", 0x58, "R3DE01", [(byte)'R', (byte)'V', (byte)'Z', 1])));
        Assert.Equal("R3DE", DolphinSaves.GameId(Disc("game.wia", 0x58, "R3DE01", [(byte)'W', (byte)'I', (byte)'A', 1])));
        Assert.Equal("RSBE", DolphinSaves.GameId(Disc("game.ciso", 0x8000, "RSBE01", Encoding.ASCII.GetBytes("CISO"))));
    }

    [Fact]
    public void Something_that_is_not_a_readable_disc_has_no_game_id()
    {
        File.WriteAllBytes(Path.Combine(_root, "zeros.iso"), new byte[0x300]);
        File.WriteAllBytes(Path.Combine(_root, "tiny.iso"), [1, 2]);
        File.WriteAllBytes(Path.Combine(_root, "game.gcz"), [0x01, 0xC0, 0x0B, 0xB1, 0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.Null(DolphinSaves.GameId(Path.Combine(_root, "zeros.iso")));
        Assert.Null(DolphinSaves.GameId(Path.Combine(_root, "tiny.iso")));
        Assert.Null(DolphinSaves.GameId(Path.Combine(_root, "game.gcz")));   // compressed: not readable cheaply
        Assert.Null(DolphinSaves.GameId(Path.Combine(_root, "missing.iso")));
    }

    [Fact]
    public void A_wii_game_is_saved_in_the_folder_named_after_its_id_in_hex()
    {
        Assert.Equal("524d4745", DolphinSaves.TitleFolderName("RMGE"));

        LaunchContext ctx = Context(null, EmulatorHost.Windows, "wii", Disc("wii.iso", 0, "RMGE01"));
        SaveItem item = Assert.Single(DolphinSaves.Items(ctx));
        Assert.True(item.IsFolder);
        Assert.Equal(Path.Combine(ctx.InstallDir, "User", "Wii", "title", "00010000", "524d4745"), item.LocalPath);
        Assert.Equal("524d4745.zip", item.ServerFileName);
        Assert.Equal("dolphin", item.Emulator);
    }

    [Fact]
    public void A_wii_game_whose_id_cannot_be_read_is_not_synced_rather_than_guessed_at()
    {
        File.WriteAllBytes(Path.Combine(_root, "odd.iso"), new byte[0x300]);
        Assert.Empty(DolphinSaves.Items(Context(null, EmulatorHost.Windows, "wii", Path.Combine(_root, "odd.iso"))));
    }

    [Fact]
    public void Each_gamecube_game_gets_a_memory_card_of_its_own_in_slot_a()
    {
        LaunchContext one = Context(null, EmulatorHost.Windows, "ngc", Disc("a.iso", 0, "GALE01"), romId: 7);
        LaunchContext two = Context(null, EmulatorHost.Windows, "ngc", Disc("b.iso", 0, "GZLE01"), romId: 8);
        EmulatorDefinition dolphin = EmulatorCatalog.ById("dolphin")!;
        dolphin.Configure!(one);

        IniFile ini = new(Path.Combine(one.InstallDir, "User", "Config", "Dolphin.ini"));
        Assert.Equal("1", ini.Get("Core", "SlotA"));
        // Dolphin adds the game's region to the configured name, so the synced file is the one it really writes
        Assert.EndsWith("romm-7.raw", ini.Get("Core", "MemcardAPath"));
        Assert.EndsWith("romm-7.USA.raw", DolphinSaves.GameCubeCard(one));
        Assert.EndsWith("romm-8.USA.raw", DolphinSaves.GameCubeCard(two));

        SaveItem item = Assert.Single(dolphin.SaveItems!(one));
        Assert.False(item.IsFolder);
        Assert.Equal(DolphinSaves.GameCubeCard(one), item.LocalPath);
    }

    [Fact]
    public void A_wii_game_leaves_the_memory_card_settings_alone()
    {
        LaunchContext ctx = Context(null, EmulatorHost.Windows, "wii", Disc("w.iso", 0, "RMGE01"));
        EmulatorCatalog.ById("dolphin")!.Configure!(ctx);
        IniFile ini = new(Path.Combine(ctx.InstallDir, "User", "Config", "Dolphin.ini"));
        Assert.Null(ini.Get("Core", "MemcardAPath"));
    }

    // ------------------------------------------------------------------ Wii Remote

    [Fact]
    public void A_wii_game_gets_an_emulated_wii_remote_with_a_nunchuk_on_the_connected_pad()
    {
        LaunchContext ctx = Context(new GamepadInfo("Xbox Series X Controller", GamepadFamily.Xbox), EmulatorHost.Windows, "wii", Disc("wii.iso", 0, "RMGE01"));
        EmulatorCatalog.ById("dolphin")!.Configure!(ctx);

        IniFile ini = new(Path.Combine(ctx.InstallDir, "User", "Config", "WiimoteNew.ini"));
        Assert.Equal("1", ini.Get("Wiimote1", "Source"));                          // an emulated remote, not a real one
        Assert.Equal("XInput/0/Gamepad", ini.Get("Wiimote1", "Device"));
        Assert.Equal("Nunchuk", ini.Get("Wiimote1", "Extension"));
        Assert.Equal("`Button A`", ini.Get("Wiimote1", "Buttons/A"));
        Assert.Equal("`Trigger R` | `Button B`", ini.Get("Wiimote1", "Buttons/B"));
        Assert.Equal("`Start`", ini.Get("Wiimote1", "Buttons/+"));
        Assert.Equal("`Pad N`", ini.Get("Wiimote1", "D-Pad/Up"));
        Assert.Equal("`Right Y+`", ini.Get("Wiimote1", "IR/Up"));                  // the pointer is the right stick...
        Assert.Equal("True", ini.Get("Wiimote1", "IR/Relative Input"));            // ...moving the cursor like a mouse
        Assert.Equal("`Left Y+`", ini.Get("Wiimote1", "Nunchuk/Stick/Up"));
        Assert.Equal("`Shoulder L`", ini.Get("Wiimote1", "Nunchuk/Buttons/C"));
        Assert.Equal("`Trigger L`", ini.Get("Wiimote1", "Nunchuk/Buttons/Z"));
        Assert.Equal("`Shoulder R`", ini.Get("Wiimote1", "Shake/Z"));
    }

    [Fact]
    public void The_wii_remote_uses_the_same_pad_naming_as_the_gamecube_pad_on_each_system()
    {
        LaunchContext linux = Context(new GamepadInfo("PS4 Controller", GamepadFamily.PlayStation), EmulatorHost.Linux, "wii", Disc("w.iso", 0, "RMGE01"));
        EmulatorCatalog.ById("dolphin")!.Configure!(linux);
        IniFile wii = new(Path.Combine(linux.InstallDir, "User", "Config", "WiimoteNew.ini"));
        IniFile gc = new(Path.Combine(linux.InstallDir, "User", "Config", "GCPadNew.ini"));
        Assert.Equal("SDL/0/PS4 Controller", wii.Get("Wiimote1", "Device"));
        Assert.Equal(gc.Get("GCPad1", "Device"), wii.Get("Wiimote1", "Device"));      // a Wii game can still use a GameCube controller
    }

    [Fact]
    public void A_gamecube_game_or_no_controller_leaves_the_wii_remote_alone()
    {
        LaunchContext gameCube = Context(new GamepadInfo("Controller", GamepadFamily.Other), EmulatorHost.Windows, "ngc", Disc("gc.iso", 0, "GALE01"));
        EmulatorCatalog.ById("dolphin")!.Configure!(gameCube);
        Assert.False(File.Exists(Path.Combine(gameCube.InstallDir, "User", "Config", "WiimoteNew.ini")));
        Assert.True(File.Exists(Path.Combine(gameCube.InstallDir, "User", "Config", "GCPadNew.ini")));

        LaunchContext noPad = Context(null, EmulatorHost.Windows, "wii", Disc("w2.iso", 0, "RMGE01"));
        EmulatorCatalog.ById("dolphin")!.Configure!(noPad);
        Assert.False(File.Exists(Path.Combine(noPad.InstallDir, "User", "Config", "WiimoteNew.ini")));
    }

    /// <summary>Every pad control named in the mappings is one Dolphin really gives an XInput or SDL gamepad (from its source).</summary>
    [Fact]
    public void Only_real_dolphin_gamepad_control_names_are_used()
    {
        string[] real =
        [
            "Button A", "Button B", "Button X", "Button Y", "Back", "Start", "Guide", "Thumb L", "Thumb R", "Shoulder L", "Shoulder R",
            "Pad N", "Pad S", "Pad W", "Pad E", "Trigger L", "Trigger R", "Motor L", "Motor R",
            "Left X-", "Left X+", "Left Y-", "Left Y+", "Right X-", "Right X+", "Right Y-", "Right Y+",
        ];
        List<string> used = DolphinControls.WiimoteBindings.Concat(DolphinControls.Bindings)
            .SelectMany(b => System.Text.RegularExpressions.Regex.Matches(b.Binding, "`([^`]+)`").Select(m => m.Groups[1].Value))
            .Distinct().ToList();
        Assert.NotEmpty(used);
        Assert.Empty(used.Except(real));

        Assert.Equal(DolphinControls.WiimoteBindings.Length, DolphinControls.WiimoteBindings.Select(b => b.Control).Distinct().Count());   // no control set twice
    }

    // ------------------------------------------------------------------ the pointer, chosen per game

    private LaunchContext WiiGame(WiiPointerMode mode)
    {
        LaunchContext ctx = Context(new GamepadInfo("PS4 Controller", GamepadFamily.PlayStation), EmulatorHost.Windows, "wii", Disc("wii.iso", 0, "RMGE01"));
        return new LaunchContext
        {
            RomPath = ctx.RomPath, InstallDir = ctx.InstallDir, ExePath = ctx.ExePath, PlatformSlug = ctx.PlatformSlug, BiosFiles = [],
            Paths = ctx.Paths, Host = ctx.Host, Gamepad = ctx.Gamepad, WiiPointer = mode,
        };
    }

    private static IniFile Wiimote(LaunchContext ctx) => new(Path.Combine(ctx.InstallDir, "User", "Config", "WiimoteNew.ini"));

    [Fact]
    public void The_right_stick_is_the_default_pointer_and_switches_the_pads_motion_pointing_off()
    {
        LaunchContext ctx = WiiGame(WiiPointerMode.RightStick);
        EmulatorCatalog.ById("dolphin")!.Configure!(ctx);
        IniFile ini = Wiimote(ctx);
        Assert.Equal("False", ini.Get("Wiimote1", "IMUIR/Enabled"));
        Assert.Equal("`Right Y+`", ini.Get("Wiimote1", "IR/Up"));                  // the stick drives the cursor
        Assert.Equal("`Gyro Yaw Left`", ini.Get("Wiimote1", "IMUGyroscope/Yaw Left"));   // shaking and tilting still reach the game
    }

    [Fact]
    public void Motion_pointing_is_switched_on_with_the_sensors_the_right_way_round()
    {
        LaunchContext ctx = WiiGame(WiiPointerMode.Motion);
        EmulatorCatalog.ById("dolphin")!.Configure!(ctx);
        IniFile ini = Wiimote(ctx);
        Assert.Equal("True", ini.Get("Wiimote1", "IMUIR/Enabled"));
        Assert.Equal("`Gyro Yaw Left`", ini.Get("Wiimote1", "IMUGyroscope/Yaw Left"));
        Assert.Equal("`Gyro Yaw Right`", ini.Get("Wiimote1", "IMUGyroscope/Yaw Right"));
    }

    [Fact]
    public void Reversed_motion_swaps_left_and_right_and_switching_back_restores_them()
    {
        LaunchContext reversed = WiiGame(WiiPointerMode.MotionReversed);
        EmulatorCatalog.ById("dolphin")!.Configure!(reversed);
        IniFile ini = Wiimote(reversed);
        Assert.Equal("True", ini.Get("Wiimote1", "IMUIR/Enabled"));
        Assert.Equal("`Gyro Yaw Right`", ini.Get("Wiimote1", "IMUGyroscope/Yaw Left"));
        Assert.Equal("`Gyro Yaw Left`", ini.Get("Wiimote1", "IMUGyroscope/Yaw Right"));

        // the next launch of a game set back to normal motion must undo the swap in the same file
        EmulatorCatalog.ById("dolphin")!.Configure!(WiiGame(WiiPointerMode.Motion));
        ini = Wiimote(reversed);
        Assert.Equal("`Gyro Yaw Left`", ini.Get("Wiimote1", "IMUGyroscope/Yaw Left"));
        Assert.Equal("`Gyro Yaw Right`", ini.Get("Wiimote1", "IMUGyroscope/Yaw Right"));
    }

    [Fact]
    public void The_choice_is_kept_per_game_and_defaults_to_the_right_stick()
    {
        AppSettings settings = new();
        Assert.Equal(WiiPointerMode.RightStick, settings.WiiPointerFor(231));

        settings.SetWiiPointer(231, WiiPointerMode.Motion);
        settings.SetWiiPointer(232, WiiPointerMode.MotionReversed);
        Assert.Equal(WiiPointerMode.Motion, settings.WiiPointerFor(231));
        Assert.Equal(WiiPointerMode.MotionReversed, settings.WiiPointerFor(232));
        Assert.Equal(WiiPointerMode.RightStick, settings.WiiPointerFor(233));      // another game is unaffected

        settings.SetWiiPointer(231, WiiPointerMode.RightStick);
        Assert.False(settings.WiiPointer.ContainsKey("231"));                      // the default needs no entry

        settings.WiiPointer["234"] = "nonsense";
        Assert.Equal(WiiPointerMode.RightStick, settings.WiiPointerFor(234));      // a damaged value falls back
        settings.WiiPointer["235"] = "99";
        Assert.Equal(WiiPointerMode.RightStick, settings.WiiPointerFor(235));
    }

    [Fact]
    public void The_choice_survives_being_saved_and_loaded()
    {
        string file = Path.Combine(_root, "settings.json");
        SettingsStore store = new(file);
        AppSettings settings = new();
        settings.SetWiiPointer(231, WiiPointerMode.MotionReversed);
        store.Save(settings);

        Assert.Equal(WiiPointerMode.MotionReversed, store.Load().WiiPointerFor(231));
    }

    [Fact]
    public void The_game_is_started_with_the_choice_made_for_that_game()
    {
        AppPaths paths = new(_root);
        paths.EnsureCreated();
        AppSettings settings = new();
        settings.SetWiiPointer(231, WiiPointerMode.Motion);
        EmulatorManager manager = new(paths, settings, EmulatorHost.Windows);
        EmulatorRequirement req = manager.GetRequirement("wii")!;

        Assert.Equal(WiiPointerMode.Motion, manager.BuildContext(req, Path.Combine(_root, "d.exe"), "a.iso", [], 231).WiiPointer);
        Assert.Equal(WiiPointerMode.RightStick, manager.BuildContext(req, Path.Combine(_root, "d.exe"), "b.iso", [], 232).WiiPointer);
    }
}
