using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests moving a Linux Xenia from its old plain binary to the AppImage without losing what the player had.</summary>
public sealed class XeniaLinuxMoveTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-move-" + Guid.NewGuid().ToString("N"));
    private string Old => Path.Combine(_root, "build", "bin", "Linux", "Release");

    public XeniaLinuxMoveTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void Saves_and_settings_in_the_old_folder_move_up_to_the_install()
    {
        string? folder = EmulatorCatalog.ById("xenia")!.Linux!.OldDataFolder;
        Write(Path.Combine(Old, "xenia_canary"), "program");
        Write(Path.Combine(Old, "content", "save.bin"), "save");
        Write(Path.Combine(Old, "xenia-canary.config.toml"), "settings");
        Write(Path.Combine(Old, "portable.txt"), "");

        EmulatorManager.MoveOldData(_root, folder!, "xenia_canary");

        Assert.Equal("save", File.ReadAllText(Path.Combine(_root, "content", "save.bin")));
        Assert.Equal("settings", File.ReadAllText(Path.Combine(_root, "xenia-canary.config.toml")));
        Assert.True(File.Exists(Path.Combine(_root, "portable.txt")));
        Assert.True(File.Exists(Path.Combine(Old, "xenia_canary")));
    }

    [Fact]
    public void What_the_install_already_has_is_not_overwritten()
    {
        Write(Path.Combine(Old, "xenia-canary.config.toml"), "old");
        Write(Path.Combine(_root, "xenia-canary.config.toml"), "new");

        EmulatorManager.MoveOldData(_root, "build/bin/Linux/Release", "xenia_canary");

        Assert.Equal("new", File.ReadAllText(Path.Combine(_root, "xenia-canary.config.toml")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Old, "xenia-canary.config.toml")));
    }

    [Fact]
    public void Xenia_on_linux_is_told_not_to_add_a_menu_entry()
    {
        File.WriteAllBytes(Path.Combine(_root, "game.xex"), []);
        LaunchContext ctx = new()
        {
            RomPath = Path.Combine(_root, "game.xex"), InstallDir = _root, ExePath = Path.Combine(_root, "AppRun"), PlatformSlug = "xbox360",
            BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Linux,
        };

        EmulatorCatalog.ById("xenia")!.Configure!(ctx);

        Assert.Contains("desktop_entry = false", File.ReadAllText(Path.Combine(_root, "xenia-canary.config.toml")));
    }
}
