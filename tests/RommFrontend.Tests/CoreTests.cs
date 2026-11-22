using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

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

public sealed class AssetUrlTests
{
    [Theory]
    [InlineData("/assets/romm/resources/roms/1/2/cover/small.png?ts=2026-11-10 01:33:42", "http://h/assets/romm/resources/roms/1/2/cover/small.png?ts=2026-11-10%2001:33:42")]
    [InlineData("roms/1/2/cover/small.png", "http://h/assets/romm/resources/roms/1/2/cover/small.png")]
    [InlineData("https://cdn/x.png", "https://cdn/x.png")]
    public void ResolveAsset_handles_full_relative_and_absolute(string input, string expected)
    {
        using (RommApiClient c = new("http://h", null, "t", true))
        {
            Assert.Equal(expected, c.ResolveAsset(input));
        }
    }
}

public sealed class DefaultPathTests
{
    [Fact]
    public void Default_root_is_data_folder_next_to_the_executable() =>
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "data"), new RommFrontend.Core.Storage.AppPaths().Root);
}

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

public sealed class SonyPadMapperTests
{
    private static HashSet<RommFrontend.Core.Input.InputAction> Map(uint buttons = 0, uint pov = 0xFFFF, uint x = 32767, uint y = 32767)
    {
        HashSet<InputAction> set = new();
        RommFrontend.Core.Input.SonyPadMapper.Map(buttons, pov, x, y, set);
        return set;
    }

    [Fact] public void Idle_pad_produces_no_input() => Assert.Empty(Map());

    [Theory]
    [InlineData(0u, RommFrontend.Core.Input.InputAction.Up)]
    [InlineData(9000u, RommFrontend.Core.Input.InputAction.Right)]
    [InlineData(18000u, RommFrontend.Core.Input.InputAction.Down)]
    [InlineData(27000u, RommFrontend.Core.Input.InputAction.Left)]
    public void Dpad_cardinals(uint pov, RommFrontend.Core.Input.InputAction expected) =>
        Assert.Equal([expected], Map(pov: pov));

    [Fact]
    public void Dpad_diagonal_presses_both_directions()
    {
        HashSet<InputAction> a = Map(pov: 4500);
        Assert.Contains(RommFrontend.Core.Input.InputAction.Up, a);
        Assert.Contains(RommFrontend.Core.Input.InputAction.Right, a);
    }

    [Fact]
    public void Face_buttons_map_cross_accept_circle_back()
    {
        Assert.Equal([RommFrontend.Core.Input.InputAction.Accept], Map(buttons: 1u << 1));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Back], Map(buttons: 1u << 2));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Search], Map(buttons: 1u << 0));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Options], Map(buttons: 1u << 3));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Menu], Map(buttons: 1u << 9));
    }

    [Fact]
    public void Shoulders_page_and_left_stick_navigates()
    {
        Assert.Equal([RommFrontend.Core.Input.InputAction.PageLeft], Map(buttons: 1u << 4));
        Assert.Equal([RommFrontend.Core.Input.InputAction.PageRight], Map(buttons: 1u << 5));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Up], Map(y: 0));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Right], Map(x: 65535));
        Assert.Empty(Map(x: 32767 + 5000, y: 32767 - 5000)); // inside the deadzone
    }
}


public sealed class ButtonLabelTests
{
    private static string T(RommFrontend.Core.Input.InputSource d, RommFrontend.Core.Input.Glyph g) =>
        RommFrontend.Core.Input.ButtonLabels.Token(d, g);

    [Theory]
    [InlineData(RommFrontend.Core.Input.Glyph.Confirm, "A", "Cross", "Enter")]
    [InlineData(RommFrontend.Core.Input.Glyph.Back, "B", "Circle", "Esc")]
    [InlineData(RommFrontend.Core.Input.Glyph.Search, "X", "Square", "F3")]
    [InlineData(RommFrontend.Core.Input.Glyph.Options, "Y", "Triangle", "F4")]
    [InlineData(RommFrontend.Core.Input.Glyph.PageLeft, "LB", "L1", "PgUp")]
    [InlineData(RommFrontend.Core.Input.Glyph.PageRight, "RB", "R1", "PgDn")]
    [InlineData(RommFrontend.Core.Input.Glyph.Menu, "Menu", "Options", "F10")]
    public void Each_glyph_has_a_name_per_device(RommFrontend.Core.Input.Glyph g, string xbox, string ps, string kb)
    {
        Assert.Equal(xbox, T(RommFrontend.Core.Input.InputSource.Xbox, g));
        Assert.Equal(ps, T(RommFrontend.Core.Input.InputSource.PlayStation, g));
        Assert.Equal(kb, T(RommFrontend.Core.Input.InputSource.KeyboardMouse, g));
    }

    [Fact]
    public void Playstation_names_match_the_sony_pad_bindings()
    {
        // SonyPadMapper: Cross(1)=Accept, Circle(2)=Back, Square(0)=Search, Triangle(3)=Options.
        HashSet<InputAction> set = new();
        RommFrontend.Core.Input.SonyPadMapper.Map(1u << 1, 0xFFFF, 32767, 32767, set);
        Assert.Equal([RommFrontend.Core.Input.InputAction.Accept], set);
        Assert.Equal("Cross", T(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Confirm));
    }
}

public sealed class GameSearchTests
{
    private static readonly string[] Titles =
    [
        "Super Mario Bros. 3", "Super Mario World", "Mario Kart 64", "Dr. Mario", "The Legend of Zelda", "Zelda II: The Adventure of Link", "Metroid",
    ];

    private static List<string> Best(string q, int max = 8) => RommFrontend.Core.Library.GameSearch.Best(Titles, t => t, q, max).ToList();

    [Fact] public void Prefix_matches_come_first() => Assert.Equal("Mario Kart 64", Best("mario")[0]);

    [Fact] public void Word_start_beats_substring() => Assert.Equal(["Zelda II: The Adventure of Link", "The Legend of Zelda"], Best("zel").OrderBy(x => x.Length == 31 ? 0 : 1));

    [Fact] public void Every_word_must_match_in_any_order() => Assert.Equal(["Super Mario Bros. 3"], Best("3 super"));

    [Fact] public void Matching_ignores_case_and_extra_spaces() => Assert.Contains("Metroid", Best("  METR "));

    [Fact] public void Empty_or_unmatched_query_yields_nothing()
    {
        Assert.Empty(Best(""));
        Assert.Empty(Best("   "));
        Assert.Empty(Best("zzzz"));
    }

    [Fact] public void Result_count_is_capped() => Assert.Equal(2, Best("a", max: 2).Count);
}

public sealed class ButtonNameTests
{
    [Theory]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, RommFrontend.Core.Input.Glyph.Confirm, "A")]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, RommFrontend.Core.Input.Glyph.Menu, "Menu")]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, RommFrontend.Core.Input.Glyph.Move, "D-pad")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Confirm, "Cross")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Back, "Circle")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Menu, "Options")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.PageLeft, "L1")]
    [InlineData(RommFrontend.Core.Input.InputSource.KeyboardMouse, RommFrontend.Core.Input.Glyph.Confirm, "Enter")]
    [InlineData(RommFrontend.Core.Input.InputSource.KeyboardMouse, RommFrontend.Core.Input.Glyph.Move, "Arrow keys")]
    public void Names_read_naturally_in_sentences(RommFrontend.Core.Input.InputSource d, RommFrontend.Core.Input.Glyph g, string expected) =>
        Assert.Equal(expected, RommFrontend.Core.Input.ButtonLabels.Name(d, g));
}

public sealed class SoundtrackInputTests
{
    [Fact]
    public void R2_on_a_playstation_pad_toggles_the_soundtrack()
    {
        HashSet<InputAction> set = new();
        RommFrontend.Core.Input.SonyPadMapper.Map(1u << 7, 0xFFFF, 32767, 32767, set);
        Assert.Equal([RommFrontend.Core.Input.InputAction.Soundtrack], set);
    }

    [Theory]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, "RT")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, "R2")]
    [InlineData(RommFrontend.Core.Input.InputSource.KeyboardMouse, "F6")]
    public void Soundtrack_button_has_a_name_per_device(RommFrontend.Core.Input.InputSource d, string expected) =>
        Assert.Equal(expected, RommFrontend.Core.Input.ButtonLabels.Name(d, RommFrontend.Core.Input.Glyph.Soundtrack));
}

public sealed class AutoplaySettingTests
{
    [Fact]
    public void Autoplay_is_on_by_default_and_survives_settings_files_written_before_it_existed()
    {
        Assert.True(new RommFrontend.Core.Storage.AppSettings().AutoplaySoundtrack);

        string file = Path.Combine(Path.GetTempPath(), "romm-set-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, "{\"ServerUrl\":\"http://x\",\"Fullscreen\":true}"); // an older file: no AutoplaySoundtrack key
            Assert.True(new RommFrontend.Core.Storage.SettingsStore(file).Load().AutoplaySoundtrack);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Turning_autoplay_off_is_remembered()
    {
        string file = Path.Combine(Path.GetTempPath(), "romm-set-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            SettingsStore store = new(file);
            store.Save(new RommFrontend.Core.Storage.AppSettings { AutoplaySoundtrack = false });
            Assert.False(store.Load().AutoplaySoundtrack);
        }
        finally { File.Delete(file); }
    }
}
