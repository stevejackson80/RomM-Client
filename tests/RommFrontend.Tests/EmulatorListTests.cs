using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class EmulatorListTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-list-" + Guid.NewGuid().ToString("N"));

    public EmulatorListTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public void Every_standalone_emulator_and_every_retroarch_core_is_listed()
    {
        var labels = EmulatorList.All.Select(l => l.Label).ToList();
        foreach (var e in EmulatorCatalog.Standalone) Assert.Contains(e.Name, labels);
        foreach (var core in PlatformCatalog.RetroArchCoreOptions.Values.SelectMany(c => c).Distinct())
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

    [Fact]
    public void The_cd_i_core_gets_its_firmware_in_the_folder_it_reads()
    {
        var bios = Path.Combine(_root, "cdimono1.zip");
        File.WriteAllText(bios, "x");
        var install = Path.Combine(_root, "ra");
        var ctx = new LaunchContext
        {
            RomPath = Path.Combine(_root, "game.chd"), InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"),
            CorePath = Path.Combine(install, "cores", "same_cdi_libretro.dll"),
            PlatformSlug = "philips-cd-i", BiosFiles = [bios], Paths = new AppPaths(_root), Host = EmulatorHost.Windows,
        };
        EmulatorCatalog.RetroArch.Configure!(ctx);
        Assert.True(File.Exists(Path.Combine(install, "system", "same_cdi", "bios", "cdimono1.zip")));
        Assert.False(File.Exists(Path.Combine(install, "system", "cdimono1.zip")));
    }
}
