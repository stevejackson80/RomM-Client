using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class MelonDsDolphinFixTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-mdf-" + Guid.NewGuid().ToString("N"));
    public MelonDsDolphinFixTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string platform, GamepadInfo? pad = null, EmulatorHost? host = null, string rom = "Game.nds")
    {
        var install = Path.Combine(_root, "emu");
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = Path.Combine(_root, rom), InstallDir = install, ExePath = Path.Combine(install, "x.exe"), PlatformSlug = platform,
            RomId = 230, BiosFiles = [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows, Gamepad = pad,
        };
    }

    [Fact]
    public void melonDS_gets_every_ds_button_assigned_from_the_controller_in_use()
    {
        var ctx = Context("nds", new GamepadInfo("Wireless Controller", GamepadFamily.PlayStation));
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);

        var ini = new IniFile(Path.Combine(ctx.InstallDir, "melonDS.toml"));
        foreach (var b in new[] { "A", "B", "X", "Y", "L", "R", "Select", "Start", "Up", "Down", "Left", "Right" })
            Assert.NotEqual("-1", Assert.IsType<string>(ini.Get("Instance0.Joystick", b)));
        Assert.Equal("2", ini.Get("Instance0.Joystick", "A"));      // Circle is the east button
        Assert.Equal("1", ini.Get("Instance0.Joystick", "B"));      // Cross, south
        Assert.Equal("257", ini.Get("Instance0.Joystick", "Up"));   // hat up
    }

    [Fact]
    public void An_xbox_pad_uses_its_own_button_numbers_and_melonDS_is_started_with_sdls_plain_drivers_on_windows()
    {
        var ctx = Context("nds", new GamepadInfo("Xbox Controller", GamepadFamily.Xbox));
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);
        var ini = new IniFile(Path.Combine(ctx.InstallDir, "melonDS.toml"));
        Assert.Equal("1", ini.Get("Instance0.Joystick", "A"));
        Assert.Equal("0", ini.Get("Instance0.Joystick", "B"));
        Assert.Equal("0", EmulatorCatalog.ById("melonds")!.Environment!["SDL_JOYSTICK_HIDAPI"]);
    }

    [Fact]
    public void Without_a_controller_melonDS_settings_are_left_alone()
    {
        var ctx = Context("nds");
        EmulatorCatalog.ById("melonds")!.Configure!(ctx);
        Assert.Null(new IniFile(Path.Combine(ctx.InstallDir, "melonDS.toml")).Get("Instance0.Joystick", "A"));
    }

    [Theory]
    [InlineData("SSXE69", "USA")]
    [InlineData("GALP01", "EUR")]
    [InlineData("GM4J01", "JAP")]
    public void A_gamecube_save_is_where_dolphin_really_keeps_it_with_the_region_added_to_the_card_name(string id, string region)
    {
        var rom = Path.Combine(_root, "Game.iso");
        var bytes = new byte[0x100];
        System.Text.Encoding.ASCII.GetBytes(id).CopyTo(bytes, 0);
        File.WriteAllBytes(rom, bytes);
        var ctx = Context("ngc", rom: "Game.iso");

        var item = Assert.Single(DolphinSaves.Items(ctx));
        Assert.Equal(Path.Combine(ctx.InstallDir, "User", "GC", $"romm-230.{region}.raw"), item.LocalPath);

        var ini = new IniFile(Path.Combine(_root, "d.ini"));
        DolphinSaves.Configure(ctx, ini);
        Assert.EndsWith("romm-230.raw", ini.Get("Core", "MemcardAPath"));    // Dolphin adds the region itself
    }

    [Fact]
    public void An_existing_card_is_found_whatever_region_dolphin_named_it_for()
    {
        var gc = Path.Combine(_root, "emu", "User", "GC");
        Directory.CreateDirectory(gc);
        File.WriteAllText(Path.Combine(gc, "romm-230.USA.raw"), "x");
        var ctx = Context("ngc");   // no readable disc
        Assert.Equal(Path.Combine(gc, "romm-230.USA.raw"), DolphinSaves.Items(ctx).Single().LocalPath);
    }
}
