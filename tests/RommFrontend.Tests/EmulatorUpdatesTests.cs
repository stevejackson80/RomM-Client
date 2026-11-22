using System.IO.Compression;
using System.Net;
using System.Text;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator updates.</summary>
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

        /// <summary>A web handler that answers the requests the test expects from fixed content.</summary>
        private sealed class Handler(FakeWeb web) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                string key = request.Method + " " + request.RequestUri;
                lock (web.Asked) web.Asked.Add(key);
                Func<HttpRequestMessage, HttpResponseMessage>? route = web.Routes.GetValueOrDefault(key);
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
        string dir = Path.Combine(_root, "emulators", id);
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

        UpdateCheckResult result = await Manager().CheckAllAsync(default);
        EmulatorUpdate update = Assert.Single(result.Updates);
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
        string dir = Path.Combine(_root, "emulators", "duckstation");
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
        EmulatorManager manager = Manager();
        manager.RecordInstalled("duckstation", new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero));
        Assert.Empty((await manager.CheckAllAsync(default)).Updates);
    }

    [Fact]
    public async Task Only_what_is_installed_is_checked_and_a_failure_is_counted_not_thrown()
    {
        Install("duckstation", DuckExe, Nov1);   // no route: the server answers 404
        UpdateCheckResult result = await Manager().CheckAllAsync(default);
        Assert.Empty(result.Updates);
        Assert.Equal((1, 1), (result.Checked, result.Failed));
        Assert.DoesNotContain(_web.Asked, a => a.Contains("dolphin"));   // nothing else is installed, so nothing else is asked
    }

    private static HttpResponseMessage Dated(string when)
    {
        HttpResponseMessage response = new(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
        response.Content.Headers.LastModified = DateTimeOffset.Parse(when);
        return response;
    }

    /// <summary>libretro's stable folder: its newest version (found as a number, not as text: 1.22.2 beats 1.9.0) and the dates of the two archives.</summary>
    private void Stable(string frontend, string cores)
    {
        _web.Routes["GET https://buildbot.libretro.com/stable/"] = _ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("<a href=\"/stable/1.9.0/\"></a><a href=\"/stable/1.22.2/\"></a><a href=\"/stable/1.10.3/\"></a>") };
        _web.Routes["HEAD https://buildbot.libretro.com/stable/1.22.2/windows/x86_64/RetroArch.7z"] = _ => Dated(frontend);
        _web.Routes["HEAD https://buildbot.libretro.com/stable/1.22.2/windows/x86_64/RetroArch_cores.7z"] = _ => Dated(cores);
    }

    private void InstallRetroArchWithGambatte(DateTime coreInstalled, DateTime? stableSince)
    {
        Install("retroarch", "retroarch.exe", Nov1);
        string cores = Path.Combine(_root, "emulators", "retroarch", "cores");
        Directory.CreateDirectory(cores);
        File.WriteAllText(Path.Combine(cores, "gambatte_libretro.dll"), "old");
        Manager().RecordInstalled("retroarch/gambatte_libretro", new DateTimeOffset(coreInstalled));
        if (stableSince is { } since) Manager().RecordInstalled("retroarch#stable", new DateTimeOffset(since));
    }

    [Fact]
    public void An_installed_emulator_and_core_are_known_and_say_when_they_arrived()
    {
        EmulatorDefinition retro = EmulatorCatalog.RetroArch;
        Assert.False(Manager().IsInstalled(retro));
        Assert.Null(Manager().InstalledSince(retro));

        DateTime at = new(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);
        InstallRetroArchWithGambatte(at, stableSince: null);
        Assert.True(Manager().IsInstalled(retro));
        Assert.True(Manager().IsInstalled(retro, "gambatte_libretro"));
        Assert.False(Manager().IsInstalled(retro, "picodrive_libretro"));
        Assert.Equal(new DateTimeOffset(at), Manager().InstalledSince(retro, "gambatte_libretro"));
    }

    [Fact]
    public void Removing_a_core_leaves_the_emulator_and_removing_the_emulator_takes_its_folder_and_records()
    {
        EmulatorDefinition retro = EmulatorCatalog.RetroArch;
        InstallRetroArchWithGambatte(new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc), stableSince: new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        Manager().RecordInstalled("retroarch", new DateTimeOffset(Nov1));

        Manager().Uninstall(retro, "gambatte_libretro");
        Assert.False(Manager().IsInstalled(retro, "gambatte_libretro"));
        Assert.True(Manager().IsInstalled(retro));

        Manager().Uninstall(retro);
        Assert.False(Manager().IsInstalled(retro));
        Assert.False(Directory.Exists(Path.Combine(_root, "emulators", "retroarch")));
        string records = File.Exists(Path.Combine(_root, "emulators", "installed.txt")) ? File.ReadAllText(Path.Combine(_root, "emulators", "installed.txt")) : "";
        Assert.DoesNotContain("retroarch", records);
    }

    [Fact]
    public async Task A_RetroArch_core_is_checked_by_the_date_of_the_stable_cores_archive()
    {
        InstallRetroArchWithGambatte(new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc), stableSince: new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc));
        Stable(frontend: "2026-10-30T00:00:00Z", cores: "2026-11-15T00:00:00Z");   // the frontend: older than the install

        UpdateCheckResult result = await Manager().CheckAllAsync(default);
        EmulatorUpdate update = Assert.Single(result.Updates);
        Assert.Equal("gambatte_libretro", update.Core);
        Assert.Equal("retroarch/gambatte_libretro", update.Key);
        Assert.Equal("RetroArch core: gambatte", update.Name);
        Assert.Equal("v1.22.2", update.Build.Label);
        Assert.EndsWith("/stable/1.22.2/windows/x86_64/RetroArch_cores.7z", update.Build.Url);
        Assert.Equal(2, result.Checked);
    }

    [Fact]
    public async Task A_stable_install_is_not_offered_the_same_release_again_on_the_next_day()
    {
        InstallRetroArchWithGambatte(new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc), stableSince: new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        Manager().RecordInstalled("retroarch", new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero));
        Stable(frontend: "2025-11-20T02:52:36Z", cores: "2025-11-20T02:52:43Z");   // a release from a year ago: nothing newer exists

        Assert.Empty((await Manager().CheckAllAsync(default)).Updates);
    }

    [Fact]
    public async Task RetroArch_installed_from_the_nightly_build_is_offered_once_to_move_to_the_stable_one()
    {
        // Nothing records the stable builds yet, so what is there came from the nightly build, however new it is.
        InstallRetroArchWithGambatte(new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc), stableSince: null);
        Manager().RecordInstalled("retroarch", new DateTimeOffset(2026, 11, 19, 0, 0, 0, TimeSpan.Zero));
        Stable(frontend: "2025-11-20T02:52:36Z", cores: "2025-11-20T02:52:43Z");

        UpdateCheckResult result = await Manager().CheckAllAsync(default);
        Assert.Equal(["retroarch", "retroarch/gambatte_libretro"], result.Updates.Select(u => u.Key).Order().ToArray());
    }


    [Fact]
    public async Task The_stable_archive_is_decoded_once_each_core_kept_as_a_small_zip_and_the_archive_deleted()
    {
        Install("retroarch", "retroarch.exe", Nov1);
        Stable(frontend: "2025-11-20T00:00:00Z", cores: "2025-11-20T00:00:00Z");
        int gets = 0;
        _web.Routes["GET https://buildbot.libretro.com/stable/1.22.2/windows/x86_64/RetroArch_cores.7z"] = _ =>
        {
            gets++;
            using (MemoryStream memory = new())
            {
                using (ZipArchive zip = new(memory, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                {
                        foreach (string? name in new[] { "gambatte_libretro.dll", "mgba_libretro.dll", "snes9x_libretro.dll" })
                            using (StreamWriter w = new(zip.CreateEntry("RetroArch-Win64/cores/" + name).Open()))
                            {
                                w.Write("new " + name);   // (the reader goes by content, so a zip stands in for the 7z)
                            }
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(memory.ToArray()) };
            }
        };
        EmulatorManager manager = Manager();
        string cores = Path.Combine(_root, "emulators", "retroarch", "cores");

        await manager.InstallAsync(new EmulatorRequirement(EmulatorCatalog.RetroArch, "gb", "gambatte_libretro", false), null, default);
        Assert.Equal("new gambatte_libretro.dll", File.ReadAllText(Path.Combine(cores, "gambatte_libretro.dll")));
        Assert.False(File.Exists(Path.Combine(cores, "mgba_libretro.dll")));   // only the core asked for is unpacked

        await manager.InstallAsync(new EmulatorRequirement(EmulatorCatalog.RetroArch, "gba", "mgba_libretro", false), null, default);
        Assert.Equal("new mgba_libretro.dll", File.ReadAllText(Path.Combine(cores, "mgba_libretro.dll")));
        Assert.Equal(1, gets);   // the second core came from its own zip: nothing was downloaded again

        // the pass that saved the rest carries on after the first core is ready: wait for it, then the big archive is gone and every core is a zip
        string kept = Path.Combine(_root, "emulators", ".cores");
        for (int i = 0; i < 200 && Directory.GetFiles(kept, "*.7z").Length > 0; i++) await Task.Delay(25);
        Assert.Empty(Directory.GetFiles(kept, "*.7z"));
        Assert.Empty(Directory.GetFiles(kept, "*.part", SearchOption.AllDirectories));
        List<string?> zips = Directory.GetFiles(Path.Combine(kept, "v1.22.2-windows"), "*.zip").Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["gambatte_libretro.dll.zip", "mgba_libretro.dll.zip", "snes9x_libretro.dll.zip"], zips);

        await manager.InstallAsync(new EmulatorRequirement(EmulatorCatalog.RetroArch, "snes", "snes9x_libretro", false), null, default);
        Assert.Equal("new snes9x_libretro.dll", File.ReadAllText(Path.Combine(cores, "snes9x_libretro.dll")));
        Assert.Equal(1, gets);   // and a third, much later, still needs no network
    }

    [Fact]
    public async Task Installing_records_the_version_and_an_update_names_the_one_it_replaces()
    {
        Stable(frontend: "2025-11-20T00:00:00Z", cores: "2025-11-20T00:00:00Z");
        _web.Routes["GET https://buildbot.libretro.com/stable/1.22.2/windows/x86_64/RetroArch.7z"] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip(("RetroArch-Win64/retroarch.exe", "x"))) };
        _web.Routes["GET https://buildbot.libretro.com/assets/frontend/info.zip"] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip(("a.info", "x"))) };
        _web.Routes["GET https://buildbot.libretro.com/stable/1.22.2/windows/x86_64/RetroArch_cores.7z"] = _ =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip(("RetroArch-Win64/cores/gambatte_libretro.dll", "g"))) };
        EmulatorManager manager = Manager();
        EmulatorDefinition retro = EmulatorCatalog.RetroArch;
        Assert.Null(manager.InstalledVersion(retro));

        await manager.InstallAsync(new EmulatorRequirement(retro, "gb", "gambatte_libretro", false), null, default);
        Assert.Equal("v1.22.2", manager.InstalledVersion(retro));
        Assert.Equal("v1.22.2", manager.InstalledVersion(retro, "gambatte_libretro"));

        manager.Uninstall(retro, "gambatte_libretro");
        Assert.Null(manager.InstalledVersion(retro, "gambatte_libretro"));   // taking it off forgets it
        Assert.Equal("v1.22.2", manager.InstalledVersion(retro));

        EmulatorUpdate update = new("retroarch", retro, null, new LatestBuild("https://x/y.7z", "y.7z", DateTimeOffset.UtcNow, "v1.23.0"), DateTimeOffset.UtcNow.AddDays(-30), "v1.22.2");
        Assert.StartsWith("v1.22.2 \u2192 v1.23.0", update.Detail);
        Assert.StartsWith("v1.23.0", (update with { InstalledVersion = null }).Detail);   // an install of unknown version just names the new one
    }

    [Fact]
    public async Task A_check_that_finds_nothing_newer_works_out_the_installed_version()
    {
        Install("retroarch", "retroarch.exe", Nov1);
        Manager().RecordInstalled("retroarch#stable", new DateTimeOffset(Nov1));
        Manager().RecordInstalled("retroarch", new DateTimeOffset(Nov1.AddDays(30)));   // installed after the stable release came out
        Stable(frontend: "2025-11-20T00:00:00Z", cores: "2025-11-20T00:00:00Z");
        EmulatorManager manager = Manager();
        Assert.Null(manager.InstalledVersion(EmulatorCatalog.RetroArch));

        UpdateCheckResult result = await manager.CheckAllAsync(default);

        Assert.DoesNotContain(result.Updates, u => u.Core is null);
        Assert.Equal("v1.22.2", manager.InstalledVersion(EmulatorCatalog.RetroArch));
    }

    [Fact]
    public async Task Updating_several_cores_unpacks_them_all_in_one_pass()
    {
        InstallRetroArchWithGambatte(new DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc), stableSince: null);
        File.WriteAllText(Path.Combine(_root, "emulators", "retroarch", "cores", "mgba_libretro.dll"), "old");
        Manager().RecordInstalled("retroarch/mgba_libretro", new DateTimeOffset(2026, 11, 19, 0, 0, 0, TimeSpan.Zero));
        Manager().RecordInstalled("retroarch", new DateTimeOffset(2026, 11, 19, 0, 0, 0, TimeSpan.Zero));
        Stable(frontend: "2025-11-20T00:00:00Z", cores: "2025-11-20T00:00:00Z");
        int gets = 0;
        _web.Routes["GET https://buildbot.libretro.com/stable/1.22.2/windows/x86_64/RetroArch_cores.7z"] = _ =>
        {
            gets++;
            using (MemoryStream memory = new())
            {
                using (ZipArchive zip = new(memory, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                {
                        foreach (string? name in new[] { "gambatte_libretro.dll", "mgba_libretro.dll" })
                            using (StreamWriter w = new(zip.CreateEntry("RetroArch-Win64/cores/" + name).Open()))
                            {
                                w.Write("stable " + name);
                            }
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(memory.ToArray()) };
            }
        };
        EmulatorManager manager = Manager();
        List<EmulatorUpdate> found = (await manager.CheckAllAsync(default)).Updates.Where(u => u.Core is not null).ToList();
        Assert.Equal(2, found.Count);

        IReadOnlyList<UpdateOutcome> outcomes = await manager.UpdateAllAsync(found, null, default);

        Assert.All(outcomes, o => Assert.Null(o.Error));
        string cores = Path.Combine(_root, "emulators", "retroarch", "cores");
        Assert.Equal("stable gambatte_libretro.dll", File.ReadAllText(Path.Combine(cores, "gambatte_libretro.dll")));
        Assert.Equal("stable mgba_libretro.dll", File.ReadAllText(Path.Combine(cores, "mgba_libretro.dll")));
        Assert.Equal(1, gets);
        Assert.DoesNotContain((await manager.CheckAllAsync(default)).Updates, u => u.Core is not null);   // and they are not offered again
    }

    [Fact]
    public async Task One_platforms_check_looks_at_its_emulator_only()
    {
        Install("duckstation", DuckExe, Nov1);
        Install("cemu", "Cemu.exe", Nov1);
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        EmulatorManager manager = Manager();
        UpdateCheckResult result = await manager.CheckAsync(manager.GetRequirement("psx")!, default);
        Assert.Single(result.Updates);
        Assert.DoesNotContain(_web.Asked, a => a.Contains("Cemu"));
    }

    private static byte[] Zip(params (string Name, string Text)[] files)
    {
        using (MemoryStream memory = new())
        {
            using (ZipArchive zip = new(memory, ZipArchiveMode.Create, leaveOpen: true))
            {
                    foreach ((string? name, string? text) in files)
                        using (StreamWriter w = new(zip.CreateEntry(name).Open()))
                        {
                            w.Write(text);
                        }
            }
            return memory.ToArray();
        }
    }

    [Fact]
    public async Task Updating_puts_the_new_files_in_place_keeps_settings_and_saves_and_records_the_install()
    {
        Install("duckstation", DuckExe, Nov1);
        string dir = Path.Combine(_root, "emulators", "duckstation");
        File.WriteAllText(Path.Combine(dir, "settings.ini"), "mine");
        Directory.CreateDirectory(Path.Combine(dir, "memcards"));
        File.WriteAllText(Path.Combine(dir, "memcards", "card.mcd"), "save");
        GitHub("stenzek/duckstation", Release("v0.2", "2026-11-10T12:00:00Z", "duckstation-windows-x64-release.zip", "https://dl/duck.zip"));
        byte[] package = Zip((DuckExe, "new"), ("settings.ini", "default"), ("resources/new.dat", "x"));
        _web.Routes["GET https://dl/duck.zip"] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(package) };

        EmulatorManager manager = Manager();
        EmulatorUpdate update = Assert.Single((await manager.CheckAllAsync(default)).Updates);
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

        EmulatorManager manager = Manager();
        IReadOnlyList<EmulatorUpdate> updates = (await manager.CheckAllAsync(default)).Updates;
        Assert.Equal(2, updates.Count);
        IReadOnlyList<UpdateOutcome> outcomes = await manager.UpdateAllAsync(updates, null, default);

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
        EmulatorManager manager = Manager();

        await manager.InstallAsync(manager.GetRequirement("psx")!, null, default);

        Assert.Contains("duckstation\t", File.ReadAllText(Path.Combine(_root, "emulators", "installed.txt")));
        Assert.Empty((await manager.CheckAllAsync(default)).Updates);
    }

    [Fact]
    public void An_update_never_replaces_a_settings_file_but_does_replace_programs()
    {
        foreach (string? settings in new[] { "settings.ini", "xemu.toml", "config.yml", "settings.xml", "retroarch.cfg", "keys.txt", "x.json" })
            Assert.True(EmulatorManager.IsSettingsFile(settings));
        foreach (string? program in new[] { "Dolphin.exe", "SDL2.dll", "gambatte_libretro.dll", "resources.bin" })
            Assert.False(EmulatorManager.IsSettingsFile(program));
    }
}
