using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for the core library: cache, settings, library sync and the RomM client.</summary>
public sealed class CoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();
    private readonly AppPaths _paths;

    public CoreTests() { _paths = new AppPaths(_root); _paths.EnsureCreated(); }

    public void Dispose() { _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    private RommApiClient Client(string user = "u", string pass = "p") => new(_server.Url, user, pass, false);

    [Fact]
    public async Task Login_failure_surfaces_a_clear_error()
    {
        using (RommApiClient c = Client(pass: "wrong"))
        {
            // Token endpoint rejects -> falls back to Basic -> server rejects -> API error
            await Assert.ThrowsAsync<RommApiException>(() => c.GetPlatformsAsync());
        }
    }

    [Fact]
    public async Task Sync_stores_platforms_and_roms_and_survives_reload()
    {
        using (RommApiClient c = Client())
        {
            LibraryService lib = new(_paths);
            LibrarySnapshot snap = await lib.SyncAsync(c, null, default);

            Assert.Equal(5, snap.Roms.Count); // 6 on the server; the Chakan save state is hidden
            Assert.DoesNotContain(snap.Platforms, p => p.Slug == "empty"); // platforms without games are hidden
            Assert.Equal("Super Nintendo", snap.Platforms.First(p => p.Slug == "snes").Title);

            LibrarySnapshot? reloaded = new LibraryService(_paths).LoadCached();
            Assert.Equal(5, reloaded!.Roms.Count);
        }
    }

    [Fact]
    public async Task Single_file_rom_is_downloaded_once_then_served_from_cache_offline()
    {
        using (RommApiClient c = Client())
        {
            CacheService cache = new(_paths, () => c);
            RommRom rom = new() { Id = 11, PlatformId = 1, PlatformSlug = "psx", FsName = "single.chd" };

            string p1 = await cache.EnsureRomAsync(rom, null, default);
            Assert.Equal("CHDDATA", await File.ReadAllTextAsync(p1));
            Assert.True(cache.IsRomCached(rom));

            // No client at all: must be a pure cache hit.
            CacheService offline = new(_paths, () => null);
            string p2 = await offline.EnsureRomAsync(rom, null, default);
            Assert.Equal(p1, p2);
            Assert.Equal(1, _server.ContentRequests);
        }
    }

    [Fact]
    public async Task Multi_file_rom_is_extracted_and_launches_the_cue()
    {
        using (RommApiClient c = Client())
        {
            CacheService cache = new(_paths, () => c);
            RommRom rom = new() { Id = 10, PlatformId = 1, PlatformSlug = "psx", FsName = "Multi Disc", HasMultipleFiles = true };

            string path = await cache.EnsureRomAsync(rom, null, default);
            Assert.EndsWith("game.cue", path);
            Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "game.bin")));
            Assert.False(File.Exists(Path.Combine(cache.RomDirectory(rom), "_download.zip")));
        }
    }

    [Fact]
    public async Task Archive_entries_cannot_escape_the_cache_directory()
    {
        using (RommApiClient c = Client())
        {
            CacheService cache = new(_paths, () => c);
            RommRom rom = new() { Id = 13, PlatformId = 1, PlatformSlug = "psx", FsName = "Evil", HasMultipleFiles = true };

            await Assert.ThrowsAsync<InvalidDataException>(() => cache.EnsureRomAsync(rom, null, default));
            Assert.False(cache.IsRomCached(rom));
            Assert.False(File.Exists(Path.Combine(_root, "cache", "roms", "psx", "escape.txt")));
        }
    }

    [Fact]
    public async Task Firmware_is_fetched_once_and_reused()
    {
        using (RommApiClient c = Client())
        {
            CacheService cache = new(_paths, () => c);
            RommPlatform platform = (await c.GetPlatformsAsync()).First(p => p.Slug == "psx");

            IReadOnlyList<string> first = await cache.EnsureFirmwareAsync(platform, null, default);
            IReadOnlyList<string> second = await cache.EnsureFirmwareAsync(platform, null, default);

            Assert.Single(first);
            Assert.Equal(first, second);
            Assert.Equal(1, _server.FirmwareRequests);
        }
    }

    [Fact]
    public void Settings_secret_is_not_stored_in_plain_text()
    {
        AppSettings s = new();
        s.SetSecret("hunter2");
        string file = Path.Combine(_root, "s.json");
        SettingsStore store = new(file);
        store.Save(s);
        Assert.DoesNotContain("hunter2", File.ReadAllText(file));
        Assert.Equal("hunter2", store.Load().GetSecret());
    }

    [Theory]
    [InlineData("genesis-slash-megadrive", "genesis")]
    [InlineData("ps", "psx")]
    [InlineData("gc", "ngc")]
    [InlineData("snes", "snes")]
    public void Platform_aliases_resolve(string slug, string canonical) =>
        Assert.Equal(canonical, PlatformCatalog.Canonical(slug));

    [Theory]
    [InlineData("psx", "duckstation")]
    [InlineData("ps2", "pcsx2")]
    [InlineData("ngc", "dolphin")]
    [InlineData("snes", "retroarch")]
    [InlineData("genesis-slash-megadrive", "retroarch")]
    public void Emulator_selection(string slug, string expected) =>
        Assert.Equal(expected, EmulatorCatalog.ForPlatform(slug, null, EmulatorHost.Windows)!.Id);

    [Fact]
    public void Unknown_platform_has_no_emulator() => Assert.Null(EmulatorCatalog.ForPlatform("zx-spectrum-next-xyz"));

    [Fact]
    public void A_valid_override_beats_the_default_emulator_and_an_invalid_one_is_ignored()
    {
        Dictionary<string, string> picodrive = new() { ["genesis"] = "retroarch/picodrive_libretro" };
        Assert.Equal("retroarch", EmulatorCatalog.ForPlatform("genesis", picodrive, EmulatorHost.Windows)!.Id);
        Assert.Equal("picodrive_libretro", EmulatorCatalog.Resolve("genesis", null, "retroarch/picodrive_libretro", EmulatorHost.Windows)!.Choice.Core);

        // RetroArch has no Wii core, so that override is not valid and Dolphin stays
        Dictionary<string, string> invalid = new() { ["wii"] = "retroarch" };
        Assert.Equal("dolphin", EmulatorCatalog.ForPlatform("wii", invalid, EmulatorHost.Windows)!.Id);
    }

    [Fact]
    public void Config_patchers_update_in_place_and_preserve_other_lines()
    {
        string cfg = Path.Combine(_root, "retroarch.cfg");
        File.WriteAllText(cfg, "video_fullscreen = \"false\"\nkeep_me = \"1\"\n");
        FlatCfg f = new(cfg); f.Set("video_fullscreen", "true"); f.Set("new_key", "x"); f.Save();
        string text = File.ReadAllText(cfg);
        Assert.Contains("video_fullscreen = \"true\"", text);
        Assert.Contains("keep_me = \"1\"", text);
        Assert.Contains("new_key = \"x\"", text);

        string ini = Path.Combine(_root, "s.ini");
        File.WriteAllText(ini, "[Main]\nFoo = 1\n[BIOS]\nX = 2\n");
        IniFile i = new(ini); i.Set("Main", "Bar", "3"); i.Set("Main", "Foo", "9"); i.Set("New", "K", "v"); i.Save();
        string t = File.ReadAllText(ini);
        Assert.Contains("Foo = 9", t); Assert.Contains("Bar = 3", t); Assert.Contains("[New]", t); Assert.Contains("X = 2", t);
        Assert.True(t.IndexOf("Bar = 3") < t.IndexOf("[BIOS]")); // inserted inside its own section
    }
}
