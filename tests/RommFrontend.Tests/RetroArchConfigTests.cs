using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for RetroArch configuration.</summary>
public sealed class RetroArchConfigTests
{
    [Fact]
    public void Configure_selects_a_working_audio_driver_and_keeps_sync_on()
    {
        string root = Path.Combine(Path.GetTempPath(), "romm-ra-" + Guid.NewGuid().ToString("N"));
        try
        {
            AppPaths paths = new(root);
            string install = Path.Combine(root, "emulators", "retroarch");
            Directory.CreateDirectory(install);
            // Simulate a stale config left by an earlier version that used the failing default.
            File.WriteAllText(Path.Combine(install, "retroarch.cfg"), "audio_driver = \"wasapi\"\naudio_sync = \"false\"\n");
            EmulatorCatalog.RetroArch.Configure!(new LaunchContext
            {
                RomPath = "x.sfc", InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"),
                PlatformSlug = "snes", CorePath = "c.dll", BiosFiles = [], Paths = paths, Host = EmulatorHost.Windows,
            });
            string cfg = File.ReadAllText(Path.Combine(install, "retroarch.cfg"));
            Assert.Contains("audio_driver = \"xaudio\"", cfg);
            Assert.DoesNotContain("wasapi", cfg);
            Assert.Contains("audio_sync = \"true\"", cfg);
            Assert.Contains("audio_enable = \"true\"", cfg);
            Assert.Contains("input_joypad_driver = \"sdl2\"", cfg);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
