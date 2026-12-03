using RommFrontend.Core.Emulators;
using System.Net;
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
        Assert.Equal("xenia_canary", EmulatorCatalog.ById("xenia")!.Linux!.OldExeName);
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

    private EmulatorManager Manager(HttpMessageHandler handler) =>
        new(new AppPaths(_root), new AppSettings(), EmulatorHost.Linux, httpOverride: new HttpClient(handler));

    private string OldInstall(EmulatorManager manager)
    {
        string dir = manager.InstallDir(EmulatorCatalog.ById("xenia")!);
        Write(Path.Combine(dir, "build", "bin", "Linux", "Release", "xenia_canary"), "program");
        Write(Path.Combine(dir, "build", "bin", "Linux", "Release", "content", "save.bin"), "save");
        return dir;
    }

    [Fact]
    public async Task An_old_install_still_counts_as_installed_and_is_offered_the_new_build_whatever_its_date()
    {
        EmulatorManager manager = Manager(new Releases());
        string dir = OldInstall(manager);
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;

        Assert.Equal(Path.GetFullPath(Path.Combine(dir, "build", "bin", "Linux", "Release", "xenia_canary")), manager.FindExe(xenia));
        EmulatorUpdate update = Assert.Single((await manager.CheckAsync([(xenia, null)], CancellationToken.None)).Updates);
        Assert.Equal("xenia", update.Key);
    }

    [Fact]
    public async Task Updating_an_old_install_moves_its_saves_to_where_the_new_build_looks()
    {
        EmulatorManager manager = Manager(new Releases());
        string dir = OldInstall(manager);
        manager.UnpackOverride = (install, _) => { Write(Path.Combine(install, "AppRun"), "new"); return Task.CompletedTask; };
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;
        EmulatorUpdate update = (await manager.CheckAsync([(xenia, null)], CancellationToken.None)).Updates[0];

        await manager.UpdateAsync(update, null, CancellationToken.None);

        Assert.Equal("save", File.ReadAllText(Path.Combine(dir, "content", "save.bin")));
        Assert.Equal(Path.Combine(dir, "AppRun"), manager.FindExe(xenia));
    }

    [Fact]
    public async Task An_update_that_fails_to_unpack_leaves_the_old_install_as_it_was()
    {
        EmulatorManager manager = Manager(new Releases());
        string dir = OldInstall(manager);
        manager.UnpackOverride = (_, _) => throw new InvalidOperationException("no");
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;
        EmulatorUpdate update = (await manager.CheckAsync([(xenia, null)], CancellationToken.None)).Updates[0];

        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.UpdateAsync(update, null, CancellationToken.None));

        Assert.True(File.Exists(Path.Combine(dir, "build", "bin", "Linux", "Release", "content", "save.bin")));
        Assert.False(Directory.Exists(Path.Combine(dir, "content")));
    }

    /// <summary>Answers like GitHub: a release with a Linux AppImage, published long ago, and the download itself.</summary>
    private sealed class Releases : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            const string release = """{"tag_name":"abc1234","published_at":"2000-01-01T00:00:00Z","assets":[{"name":"xenia_canary_linux.AppImage","browser_download_url":"https://github.com/xenia-canary/xenia-canary/releases/download/abc1234/xenia_canary_linux.AppImage","updated_at":"2000-01-01T00:00:00Z"}]}""";
            bool download = request.RequestUri!.AbsolutePath.EndsWith(".AppImage", StringComparison.Ordinal);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(download ? "image" : release) });
        }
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
