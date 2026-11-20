using System.IO.Compression;
using System.Net;
using System.Text;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class EmulatorUpdatesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-emuupd-" + Guid.NewGuid().ToString("N"));
    private readonly FakeWeb _web = new();

    public void Dispose() { _web.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    /// <summary>A web server in memory: GitHub's release feed, a download, and the build server's file dates.</summary>
    private sealed class FakeWeb : IDisposable
    {
        public readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> Routes = new();
        public readonly List<string> Asked = [];
        public HttpClient Client { get; }
        public FakeWeb() => Client = new HttpClient(new Handler(this));
        public void Dispose() => Client.Dispose();

        private sealed class Handler(FakeWeb web) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                var key = request.Method + " " + request.RequestUri;
                lock (web.Asked) web.Asked.Add(key);
                var route = web.Routes.GetValueOrDefault(key);
                return Task.FromResult(route is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : route(request));
            }
        }
    }

    private EmulatorManager Manager() => new(new AppPaths(_root), new AppSettings(), EmulatorHost.Windows, null, _web.Client);

    private static string Release(string tag, string published, string asset, string url) =>
        "{\"tag_name\":\"" + tag + "\",\"published_at\":\"" + published + "\",\"assets\":[{\"name\":\"" + asset +
        "\",\"browser_download_url\":\"" + url + "\",\"updated_at\":\"" + published + "\"}]}";

    private void GitHub(string repo, string json) =>
        _web.Routes["GET https://api.github.com/repos/" + repo + "/releases/latest"] =
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private void Install(string id, string exe, DateTime installedUtc)
    {
        var dir = Path.Combine(_root, "emulators", id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, exe), "old");
        Manager().RecordInstalled(id, new DateTimeOffset(installedUtc));   // (a folder's creation date cannot be set on Linux, so it is recorded)
    }

    private const string DuckExe = "duckstation-qt-x64-ReleaseLTCG.exe";
    private static readonly DateTime Nov1 = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task A_release_after_the_install_is_an_update_and_an_older_one_is_not()
    {
        Install("duckstation", DuckExe, Nov1);
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));

        var result = await Manager().CheckAllAsync(default);
        var update = Assert.Single(result.Updates);
        Assert.Equal("duckstation", update.Key);
        Assert.Equal("v0.2", update.Build.Label);
        Assert.Contains("DuckStation", update.Name);
        Assert.Equal((1, 0), (result.Checked, result.Failed));

        Manager().RecordInstalled("duckstation", new DateTimeOffset(2026, 11, 12, 0, 0, 0, TimeSpan.Zero));   // installed after that release
        Assert.Empty((await Manager().CheckAllAsync(default)).Updates);
    }

    [Fact]
    public async Task An_emulator_with_no_record_is_dated_by_when_its_folder_was_made()
    {
        if (!OperatingSystem.IsWindows()) return;   // a folder's creation date can only be set on Windows (it is the real one elsewhere)
        var dir = Path.Combine(_root, "emulators", "duckstation");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, DuckExe), "old");
        Directory.SetCreationTimeUtc(dir, Nov1);
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        Assert.Single((await Manager().CheckAllAsync(default)).Updates);

        Directory.SetCreationTimeUtc(dir, new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc));
        Assert.Empty((await Manager().CheckAllAsync(default)).Updates);
    }

    [Fact]
    public async Task What_was_recorded_as_installed_wins_over_the_folders_date()
    {
        Install("duckstation", DuckExe, Nov1);
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        var manager = Manager();
        manager.RecordInstalled("duckstation", new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero));
        Assert.Empty((await manager.CheckAllAsync(default)).Updates);
    }

    [Fact]
    public async Task Only_what_is_installed_is_checked_and_a_failure_is_counted_not_thrown()
    {
        Install("duckstation", DuckExe, Nov1);   // no route: the server answers 404
        var result = await Manager().CheckAllAsync(default);
        Assert.Empty(result.Updates);
        Assert.Equal((1, 1), (result.Checked, result.Failed));
        Assert.DoesNotContain(_web.Asked, a => a.Contains("dolphin"));   // nothing else is installed, so nothing else is asked
    }

    [Fact]
    public async Task A_nightly_build_a_day_or_two_newer_is_not_an_update_because_they_are_rebuilt_every_night()
    {
        Install("retroarch", "retroarch.exe", Nov1);
        var cores = Path.Combine(_root, "emulators", "retroarch", "cores");
        Directory.CreateDirectory(cores);
        File.WriteAllText(Path.Combine(cores, "gambatte_libretro.dll"), "old");
        Manager().RecordInstalled("retroarch/gambatte_libretro", new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero));
        static HttpResponseMessage Dated(string when)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
            response.Content.Headers.LastModified = DateTimeOffset.Parse(when);
            return response;
        }
        _web.Routes["HEAD https://buildbot.libretro.com/nightly/windows/x86_64/RetroArch.7z"] = _ => Dated("2026-10-30T00:00:00Z");
        _web.Routes["HEAD https://buildbot.libretro.com/nightly/windows/x86_64/latest/gambatte_libretro.dll.zip"] = _ => Dated("2026-11-12T06:00:00Z");   // two days on

        Assert.Empty((await Manager().CheckAllAsync(default)).Updates);

        _web.Routes["HEAD https://buildbot.libretro.com/nightly/windows/x86_64/latest/gambatte_libretro.dll.zip"] = _ => Dated("2026-11-18T06:00:00Z");   // a week and more
        Assert.Single((await Manager().CheckAllAsync(default)).Updates);
    }

    [Fact]
    public async Task A_RetroArch_core_is_checked_by_its_files_date_on_the_build_server()
    {
        Install("retroarch", "retroarch.exe", Nov1);
        var cores = Path.Combine(_root, "emulators", "retroarch", "cores");
        Directory.CreateDirectory(cores);
        File.WriteAllText(Path.Combine(cores, "gambatte_libretro.dll"), "old");
        Manager().RecordInstalled("retroarch/gambatte_libretro", new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.Zero));
        static HttpResponseMessage Dated(string when)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
            response.Content.Headers.LastModified = DateTimeOffset.Parse(when);
            return response;
        }
        _web.Routes["HEAD https://buildbot.libretro.com/nightly/windows/x86_64/RetroArch.7z"] = _ => Dated("2026-10-30T00:00:00Z");   // the frontend: older
        _web.Routes["HEAD https://buildbot.libretro.com/nightly/windows/x86_64/latest/gambatte_libretro.dll.zip"] = _ => Dated("2026-11-15T00:00:00Z");

        var result = await Manager().CheckAllAsync(default);
        var update = Assert.Single(result.Updates);
        Assert.Equal("gambatte_libretro", update.Core);
        Assert.Equal("retroarch/gambatte_libretro", update.Key);
        Assert.Equal("RetroArch core: gambatte", update.Name);
        Assert.Equal(2, result.Checked);
    }

    [Fact]
    public async Task One_platforms_check_looks_at_its_emulator_only()
    {
        Install("duckstation", DuckExe, Nov1);
        Install("cemu", "Cemu.exe", Nov1);
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        var manager = Manager();
        var result = await manager.CheckAsync(manager.GetRequirement("psx")!, default);
        Assert.Single(result.Updates);
        Assert.DoesNotContain(_web.Asked, a => a.Contains("Cemu"));
    }

    private static byte[] Zip(params (string Name, string Text)[] files)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in files)
                using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write(text);
        return memory.ToArray();
    }

    [Fact]
    public async Task Updating_puts_the_new_files_in_place_keeps_settings_and_saves_and_records_the_install()
    {
        Install("duckstation", DuckExe, Nov1);
        var dir = Path.Combine(_root, "emulators", "duckstation");
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "mine");
        Directory.CreateDirectory(Path.Combine(dir, "memcards"));
        File.WriteAllText(Path.Combine(dir, "memcards", "card.mcd"), "save");
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        var package = Zip((DuckExe, "new"), ("settings.ini", "default"), ("resources/new.dat", "x"));
        _web.Routes["GET https://dl/duck.zip"] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(package) };

        var manager = Manager();
        var update = Assert.Single((await manager.CheckAllAsync(default)).Updates);
        await manager.UpdateAsync(update, null, default);

        Assert.Equal("new", File.ReadAllText(Path.Combine(dir, DuckExe)));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(dir, "settings.ini")));                 // the player's settings are never replaced
        Assert.Equal("save", File.ReadAllText(Path.Combine(dir, "memcards", "card.mcd")));        // and neither is anything the package does not hold
        Assert.True(File.Exists(Path.Combine(dir, "resources", "new.dat")));
        Assert.Empty((await manager.CheckAllAsync(default)).Updates);                              // recorded, so it is not offered again
    }

    [Fact]
    public async Task Several_updates_run_together_and_one_failing_does_not_stop_the_rest()
    {
        Install("duckstation", DuckExe, Nov1);
        Install("cemu", "Cemu.exe", Nov1);
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        GitHub("Cemu-Project/Cemu", Release("v2.7", "2026-11-10T12:00:00Z", "cemu-2.7-windows-x64.zip", "https://dl/cemu.zip"));
        _web.Routes["GET https://dl/duck.zip"] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip((DuckExe, "new"))) };
        // the Cemu download is missing: 404

        var manager = Manager();
        var updates = (await manager.CheckAllAsync(default)).Updates;
        Assert.Equal(2, updates.Count);
        var outcomes = await manager.UpdateAllAsync(updates, null, default);

        Assert.Null(outcomes.Single(o => o.Update.Key == "duckstation").Error);
        Assert.NotNull(outcomes.Single(o => o.Update.Key == "cemu").Error);
        Assert.Equal("new", File.ReadAllText(Path.Combine(_root, "emulators", "duckstation", DuckExe)));
        Assert.Equal("old", File.ReadAllText(Path.Combine(_root, "emulators", "cemu", "Cemu.exe")));   // the failed one is untouched
    }

    [Fact]
    public async Task A_first_install_is_recorded_so_that_a_build_published_before_it_is_never_offered()
    {
        GitHub("stenzek/duckstation", Release("v0.1", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        _web.Routes["GET https://dl/duck.zip"] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip((DuckExe, "first"))) };
        var manager = Manager();

        await manager.InstallAsync(manager.GetRequirement("psx")!, null, default);

        Assert.Contains("duckstation\t", File.ReadAllText(Path.Combine(_root, "emulators", "installed.txt")));
        Assert.Empty((await manager.CheckAllAsync(default)).Updates);
    }

    [Fact]
    public void An_update_never_replaces_a_settings_file_but_does_replace_programs()
    {
        foreach (var settings in new[] { "settings.ini", "xemu.toml", "config.yml", "settings.xml", "retroarch.cfg", "keys.txt", "x.json" })
            Assert.True(EmulatorManager.IsSettingsFile(settings));
        foreach (var program in new[] { "Dolphin.exe", "SDL2.dll", "gambatte_libretro.dll", "resources.bin" })
            Assert.False(EmulatorManager.IsSettingsFile(program));
    }
}
