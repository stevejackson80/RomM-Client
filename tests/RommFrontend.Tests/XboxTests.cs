using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for the Xbox and Xbox 360 emulator setup.</summary>
public sealed class XboxTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xbox-" + Guid.NewGuid().ToString("N"));

    public XboxTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string File_(string name, int size, byte fill = 1)
    {
        string path = Path.Combine(_root, "bios", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Enumerable.Repeat(fill, size).ToArray());
        return path;
    }

    private string[] Everything() =>
    [
        File_("mcpx_1.0.bin", 512),
        File_("Complex_4627.bin", 1024 * 1024),
        File_("xbox_hdd.qcow2", 4096),
    ];

    [Theory]
    [InlineData("xbox", "xemu")]
    [InlineData("microsoft-xbox", "xemu")]
    public void Xbox_games_use_xemu(string slug, string expected) => Assert.Equal(expected, EmulatorCatalog.ForPlatform(slug, null, EmulatorHost.Windows)!.Id);

    [Theory]
    [InlineData("xbox360")]
    [InlineData("xbox-360")]
    [InlineData("microsoft-xbox-360")]
    public void Xbox_360_games_use_xenia_not_xemu(string slug) => Assert.Equal("xenia", EmulatorCatalog.ForPlatform(slug, null, EmulatorHost.Windows)!.Id);

    [Fact]
    public void Xenia_launches_the_game_fullscreen_and_keeps_its_config_beside_the_exe()
    {
        string install = Path.Combine(_root, "xenia");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "xenia-canary.config.toml"), "[Display]\nvsync = true\n");
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;
        LaunchContext ctx = Context(install, [], host: EmulatorHost.Windows);   // Linux adds its storage folder (LinuxEmulatorTests)

        xenia.Configure!(ctx);

        Assert.True(File.Exists(Path.Combine(install, "portable.txt")));
        string toml = File.ReadAllText(Path.Combine(install, "xenia-canary.config.toml"));
        Assert.Contains("fullscreen = true", toml);
        Assert.Contains("discord = false", toml);
        Assert.Contains("vsync = true", toml);   // xenia's own settings survive
        Assert.Equal("\"C:\\games\\Halo.iso\" --fullscreen=true", xenia.BuildArguments(ctx));
        Assert.Null(xenia.CheckFirmware);        // the 360 needs no console files
    }

    [Fact]
    public void The_three_files_are_told_apart_wherever_the_server_puts_them()
    {
        XboxFiles x = XboxFiles.Classify(Everything().Reverse());
        Assert.EndsWith("mcpx_1.0.bin", x.Mcpx);
        Assert.EndsWith("Complex_4627.bin", x.Bios);
        Assert.EndsWith("xbox_hdd.qcow2", x.Hdd);
        Assert.Null(x.Problem());
    }

    [Fact]
    public void A_boot_rom_is_recognised_by_size_even_if_the_name_is_odd()
    {
        XboxFiles x = XboxFiles.Classify([File_("boot.bin", 512), File_("bios.bin", 512 * 1024), File_("disk.qcow2", 2048)]);
        Assert.EndsWith("boot.bin", x.Mcpx);
        Assert.EndsWith("bios.bin", x.Bios);
    }

    [Fact]
    public void Missing_files_are_named_in_the_message()
    {
        string problem = XboxFiles.Classify([File_("mcpx_1.0.bin", 512)]).Problem()!;
        Assert.Contains("BIOS", problem);
        Assert.Contains("hard disk", problem);
        Assert.DoesNotContain("MCPX", problem);
        Assert.Contains("RomM", problem);

        Assert.NotNull(XboxFiles.Classify([]).Problem());
    }

    [Fact]
    public void The_firmware_is_checked_before_the_game_is_downloaded()
    {
        EmulatorDefinition xemu = EmulatorCatalog.ById("xemu")!;
        Assert.NotNull(xemu.CheckFirmware!([], "install"));
        Assert.Null(xemu.CheckFirmware!(Everything(), "install"));
    }

    private LaunchContext Context(string install, IReadOnlyList<string> bios, string rom = "C:\\games\\Halo.iso", EmulatorHost? host = null)
    {
        AppPaths paths = new(Path.Combine(_root, "data"));
        paths.EnsureCreated();
        return new LaunchContext
        {
            RomPath = rom, InstallDir = install, ExePath = Path.Combine(install, "xemu.exe"),
            PlatformSlug = "xbox", BiosFiles = bios, Paths = paths, RomId = 7, Host = host ?? EmulatorHost.Current,
        };
    }

    [Fact]
    public void Launch_configures_portable_xemu_with_the_server_files()
    {
        string install = Path.Combine(_root, "xemu");
        Directory.CreateDirectory(install);
        EmulatorDefinition xemu = EmulatorCatalog.ById("xemu")!;
        LaunchContext ctx = Context(install, Everything());

        xemu.Configure!(ctx);

        string toml = File.ReadAllText(Path.Combine(install, "xemu.toml"));   // its presence beside the exe is what makes xemu portable
        Assert.Contains("[sys.files]", toml);
        Assert.Contains($"bootrom_path = '{Path.Combine(install, "xbox", "mcpx_1.0.bin")}'", toml);
        Assert.Contains($"flashrom_path = '{Path.Combine(install, "xbox", "Complex_4627.bin")}'", toml);
        Assert.Contains($"hdd_path = '{Path.Combine(install, "xbox", "hdd-7.qcow2")}'", toml);
        Assert.Contains("fullscreen_on_startup = true", toml);
        Assert.Contains("show_welcome = false", toml);
        Assert.Equal(512, new FileInfo(Path.Combine(install, "xbox", "mcpx_1.0.bin")).Length);

        Assert.Equal("-full-screen -dvd_path \"C:\\games\\Halo.iso\"", xemu.BuildArguments(ctx));
    }

    [Fact]
    public void The_hard_disk_is_copied_once_and_never_overwritten_because_it_holds_the_saves()
    {
        string install = Path.Combine(_root, "xemu");
        Directory.CreateDirectory(install);
        EmulatorDefinition xemu = EmulatorCatalog.ById("xemu")!;
        string[] files = Everything();
        xemu.Configure!(Context(install, files));

        string hdd = Path.Combine(install, "xbox", "hdd-7.qcow2");
        File.WriteAllText(hdd, "game saves written by xemu");          // the emulator modifies its disk
        xemu.Configure!(Context(install, files));                       // next launch

        Assert.Equal("game saves written by xemu", File.ReadAllText(hdd));
        Assert.Equal(4096, new FileInfo(files[2]).Length);              // the server's copy stays pristine
    }

    [Fact]
    public void Launch_settings_are_updated_without_losing_what_xemu_wrote()
    {
        string install = Path.Combine(_root, "xemu");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "xemu.toml"), "[general]\nshow_welcome = true\n\n[audio]\nvolume = 0.5\n");
        EmulatorDefinition xemu = EmulatorCatalog.ById("xemu")!;

        xemu.Configure!(Context(install, Everything()));

        string toml = File.ReadAllText(Path.Combine(install, "xemu.toml"));
        Assert.Contains("show_welcome = false", toml);
        Assert.Contains("volume = 0.5", toml);
    }

    [Fact]
    public void Launching_without_the_console_files_explains_what_is_missing()
    {
        string install = Path.Combine(_root, "xemu");
        Directory.CreateDirectory(install);
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => EmulatorCatalog.ById("xemu")!.Configure!(Context(install, [])));
        Assert.Contains("firmware", ex.Message);
    }
}
