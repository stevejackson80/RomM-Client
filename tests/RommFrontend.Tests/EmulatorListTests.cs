using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator list.</summary>
public sealed class EmulatorListTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-list-" + Guid.NewGuid().ToString("N"));

    public EmulatorListTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public void Every_standalone_emulator_and_every_retroarch_core_is_listed()
    {
        List<string> labels = EmulatorList.All.Select(l => l.Label).ToList();
        foreach (EmulatorDefinition e in EmulatorCatalog.Standalone) Assert.Contains(e.Name, labels);
        foreach (string? core in PlatformCatalog.RetroArchCoreOptions.Values.SelectMany(c => c).Distinct())
            Assert.Contains("RetroArch · " + PlatformCatalog.CoreLabel(core), labels);
        Assert.Equal(labels.Count, labels.Distinct().Count());
    }

    [Fact]
    public void A_label_finds_its_entry_and_a_bare_name_finds_the_emulator()
    {
        Assert.Equal("same_cdi_libretro", EmulatorList.Find("RetroArch · SAME_CDi")!.Core);
        Assert.Equal("ppsspp", EmulatorList.Find("PPSSPP")!.Emulator.Id);
        Assert.Equal("retroarch", EmulatorList.Find("RetroArch")!.Emulator.Id);
    }

    private string Configure(string core, string platform, params string[] files)
    {
        string install = Path.Combine(_root, "ra-" + core);
        List<string> bios = files.Select(f => { string p = Path.Combine(_root, f); File.WriteAllText(p, "x"); return p; }).ToList();
        LaunchContext ctx = new()
        {
            RomPath = Path.Combine(_root, "game.chd"), InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"),
            CorePath = Path.Combine(install, "cores", core + ".dll"),
            PlatformSlug = platform, BiosFiles = bios, Paths = new AppPaths(_root), Host = EmulatorHost.Windows,
        };
        EmulatorCatalog.RetroArch.Configure!(ctx);
        return Path.Combine(install, "system");
    }

    [Theory]
    [InlineData("same_cdi_libretro", "philips-cd-i", "cdimono1.zip", "same_cdi/bios")]
    [InlineData("flycast_libretro", "dc", "dc_boot.bin", "dc")]
    [InlineData("fuse_libretro", "zxs", "128p-0.rom", "fuse")]
    [InlineData("fbneo_libretro", "neogeo", "neogeo.zip", "fbneo")]
    [InlineData("kronos_libretro", "saturn", "saturn_bios.bin", "kronos")]
    public void A_core_that_reads_a_firmware_folder_gets_its_firmware_only_there(string core, string platform, string file, string folder)
    {
        string system = Configure(core, platform, file);
        Assert.True(File.Exists(Path.Combine(system, folder, file)));
        Assert.False(File.Exists(Path.Combine(system, file)));
    }

    [Fact]
    public void A_core_with_no_firmware_folder_gets_its_firmware_in_system()
    {
        string system = Configure("picodrive_libretro", "segacd", "bios_CD_U.bin");
        Assert.True(File.Exists(Path.Combine(system, "bios_CD_U.bin")));
    }

    [Fact]
    public void Kronos_cartridge_roms_stay_in_system_and_its_bios_goes_in_its_folder()
    {
        string system = Configure("kronos_libretro", "saturn", "saturn_bios.bin", "mpr-18811-mx.ic1");
        Assert.True(File.Exists(Path.Combine(system, "kronos", "saturn_bios.bin")));
        Assert.True(File.Exists(Path.Combine(system, "mpr-18811-mx.ic1")));
    }
}
