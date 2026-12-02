using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for the check for new or different files on the server, for a game that was downloaded earlier.</summary>
public sealed class ContentCheckTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-content-check-" + Guid.NewGuid().ToString("N"));

    public ContentCheckTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static RommRomFile F(int id, string name, string? category, long size, string? path = null) =>
        new() { Id = id, FileName = name, Category = category, FileSizeBytes = size, FilePath = path };

    [Fact]
    public void Game_files_are_new_or_changed_against_the_note_and_unchanged_ones_are_not_listed()
    {
        RommRom rom = new() { Files = [F(1, "a.iso", "game", 100), F(2, "b.iso", "game", 250), F(3, "ost.flac", "soundtrack", 9)] };
        string note = ContentCheck.GameNote(rom);

        Assert.Empty(ContentCheck.GameChanges(rom, note));                                    // nothing changed; the soundtrack is not a game file

        rom.Files[1].FileSizeBytes = 260;
        rom.Files.Add(F(4, "c.iso", "game", 5));
        IReadOnlyList<ContentChange> changes = ContentCheck.GameChanges(rom, note);
        Assert.Equal(2, changes.Count);
        Assert.Contains(changes, c => c.Name == "b.iso" && !c.IsNew && c.Group == ContentGroup.Game);
        Assert.Contains(changes, c => c.Name == "c.iso" && c.IsNew);

        Assert.Empty(ContentCheck.GameChanges(new RommRom(), note));                            // no file details at all: nothing is known
    }

    [Fact]
    public void Extra_files_are_listed_when_they_are_missing_or_another_size_and_never_outside_the_folder()
    {
        string root = Path.Combine(_root, "dlc");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "Same.zip"), "12345");
        File.WriteAllText(Path.Combine(root, "Other.zip"), "12345");
        Directory.CreateDirectory(Path.Combine(root, "update"));
        File.WriteAllText(Path.Combine(root, "update", "tu1"), "1");

        List<RommRomFile> files =
        [
            F(1, "Same.zip", "dlc", 5, "roms/x/Game/dlc"),
            F(2, "Other.zip", "dlc", 99, "roms/x/Game/dlc"),
            F(3, "New.zip", "dlc", 7, "roms/x/Game/dlc"),
            F(4, "tu1", "update", 1, "roms/x/Game/update"),
            F(5, "tu2", "update", 2, "roms/x/Game/update"),
            F(6, "../../escape.zip", "dlc", 1, "roms/x/Game/dlc"),
        ];

        IReadOnlyList<ContentChange> changes = ContentCheck.ExtraChanges(files, root);

        Assert.Equal(["Other.zip", "New.zip", "tu2"], changes.Select(c => c.Name).ToArray());
        Assert.False(changes[0].IsNew);
        Assert.Equal(ContentGroup.Update, changes[2].Group);
        Assert.Equal(ContentGroup.Extra, changes[1].Group);
    }

    [Fact]
    public void The_key_names_the_same_changes_in_any_order_and_differs_when_they_do()
    {
        ContentChange a = new("a.zip", 1, ContentGroup.Extra, true);
        ContentChange b = new("b.zip", 2, ContentGroup.Update, false);
        Assert.Equal(new ContentChanges([a, b]).Key, new ContentChanges([b, a]).Key);
        Assert.NotEqual(new ContentChanges([a]).Key, new ContentChanges([a, b]).Key);

        Assert.True(new ContentChanges([]).IsEmpty);
        Assert.False(new ContentChanges([a, b]).GameChanged);
        Assert.True(new ContentChanges([new("g.iso", 5, ContentGroup.Game, false)]).GameChanged);
        Assert.Equal(3, new ContentChanges([a, b]).Bytes);
    }

    [Fact]
    public void Only_the_updates_the_server_holds_that_are_newer_than_the_installed_version_are_listed_for_the_PS3()
    {
        RommRomFile server = F(9, "BLUS30443_02.50.pkg", "update", 4000);
        Ps3UpdateStatus status = new("BLUS30443", "01.00",
        [
            new Ps3Patch("01.00", 10, "", "http://sony/1", null),
            new Ps3Patch("02.50", 4000, "", "", server),
            new Ps3Patch("02.60", 5000, "", "http://sony/3", null),   // Sony has it and the server does not, which this check leaves alone
        ]);

        IReadOnlyList<ContentChange> changes = ContentCheck.Ps3Changes(status);

        ContentChange only = Assert.Single(changes);
        Assert.Equal("BLUS30443_02.50.pkg", only.Name);
        Assert.Equal(ContentGroup.Update, only.Group);
    }

    [Fact]
    public async Task The_file_list_is_refreshed_and_an_unknown_game_or_an_unreachable_server_just_says_no()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);

                RommRom rom = new() { Id = 173, PlatformId = 9, PlatformSlug = "xbox360", FsName = "Arcade Pinball" };
                Assert.True(await cache.RefreshFileListAsync(rom, TimeSpan.FromSeconds(5), default));
                Assert.Single(rom.Files);

                RommRom missing = new() { Id = 4040, PlatformId = 9, PlatformSlug = "xbox360" };
                Assert.False(await cache.RefreshFileListAsync(missing, TimeSpan.FromSeconds(5), default));
            }
        }
        CacheService offline = new(new AppPaths(_root), () => null);
        Assert.False(await offline.RefreshFileListAsync(new RommRom { Id = 1 }, TimeSpan.FromSeconds(5), default));
    }

    [Fact]
    public void A_game_downloaded_before_files_were_noted_takes_the_server_as_its_baseline_and_then_sees_changes()
    {
        AppPaths paths = new(_root);
        paths.EnsureCreated();
        CacheService cache = new(paths, () => null);
        RommRom rom = new() { Id = 31, PlatformId = 1, PlatformSlug = "psx", Files = [F(1, "g.iso", "game", 100)] };
        Directory.CreateDirectory(cache.RomDirectory(rom));
        File.WriteAllText(Path.Combine(cache.RomDirectory(rom), ".complete"), "x");   // downloaded before this existed

        Assert.Empty(cache.GameChangesOrBaseline(rom));                       // the baseline
        rom.Files[0].FileSizeBytes = 120;
        ContentChange change = Assert.Single(cache.GameChangesOrBaseline(rom));
        Assert.Equal("g.iso", change.Name);

        Assert.Null(cache.IgnoredChanges(rom));
        cache.IgnoreChanges(rom, "key");
        Assert.Equal("key", cache.IgnoredChanges(rom));
    }

    [Fact]
    public async Task Missing_extra_files_are_not_fetched_when_the_player_leaves_them()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                RommRom rom = new() { Id = 172, PlatformId = 9, PlatformSlug = "xbox360", FsName = "Game", Files = [F(31, "Pack.zip", "dlc", 5, "roms/x/Game/dlc")] };

                Assert.Null(await cache.EnsureDlcAsync(rom, null, default, fetchMissing: false));   // none here yet, none fetched
                Assert.Equal(0, server.ContentRequests);

                Assert.NotNull(await cache.EnsureDlcAsync(rom, null, default));
                Assert.Equal(1, server.ContentRequests);
                Assert.Empty(cache.ExtraChanges(rom, includeUpdates: false));                         // now it is here
            }
        }
    }

    [Fact]
    public async Task A_game_downloaded_now_is_cached_and_has_nothing_to_compare_when_the_server_lists_no_files()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                RommRom rom = new() { Id = 11, PlatformId = 1, PlatformSlug = "psx", FsName = "single.chd" };   // as the list gives it: no file details

                await cache.EnsureRomAsync(rom, null, default);

                Assert.True(cache.IsRomCached(rom));
                Assert.Empty(cache.GameChangesOrBaseline(rom));
                // The server had no details for this game, so no note was made from the library's list (it can give the files differently).
                Assert.False(File.Exists(Path.Combine(cache.RomDirectory(rom), ".gamefiles")));
            }
        }
    }

    [Fact]
    public async Task A_game_downloaded_with_its_details_records_them_as_the_baseline_for_the_check()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                RommRom rom = new() { Id = 173, PlatformId = 9, PlatformSlug = "xbox360", FsName = "Arcade Pinball" };

                await cache.EnsureRomAsync(rom, null, default);

                Assert.True(File.Exists(Path.Combine(cache.RomDirectory(rom), ".gamefiles")));
                Assert.Empty(cache.GameChangesOrBaseline(rom));
            }
        }
    }

    [Fact]
    public async Task A_changed_game_is_downloaded_again_and_a_failed_download_puts_the_old_copy_back()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                string progress = Path.Combine(paths.Emulators, "xenia", "save.bin");   // saved progress is outside the cache
                Directory.CreateDirectory(Path.GetDirectoryName(progress)!);
                File.WriteAllText(progress, "PROGRESS");

                RommRom rom = new() { Id = 11, PlatformId = 1, PlatformSlug = "psx", FsName = "single.chd" };
                string path = await cache.EnsureRomAsync(rom, null, default);
                File.WriteAllText(path, "OLD");
                string extra = Path.Combine(cache.DlcDirectory(rom), "Pack.zip");   // extra content already downloaded
                Directory.CreateDirectory(cache.DlcDirectory(rom));
                File.WriteAllText(extra, "DLC");
                string again = await cache.ReplaceRomAsync(rom, null, default);
                Assert.Equal("CHDDATA", File.ReadAllText(again));
                Assert.Equal("DLC", File.ReadAllText(extra));                     // not fetched again for a changed game file
                Assert.False(Directory.Exists(cache.RomDirectory(rom) + ".old"));
                Assert.Equal("PROGRESS", File.ReadAllText(progress));

                RommRom gone = new() { Id = 4040, PlatformId = 1, PlatformSlug = "psx", FsName = "gone.chd" };   // the server has no such game
                string dir = cache.RomDirectory(gone);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, ".complete"), "x");
                File.WriteAllText(Path.Combine(dir, ".launch"), "gone.chd");
                File.WriteAllText(Path.Combine(dir, "gone.chd"), "KEEP");

                await Assert.ThrowsAnyAsync<Exception>(() => cache.ReplaceRomAsync(gone, null, default));

                Assert.True(cache.IsRomCached(gone));
                Assert.Equal("KEEP", File.ReadAllText(Path.Combine(dir, "gone.chd")));
                Assert.False(Directory.Exists(dir + ".old"));
            }
        }
    }

    [Fact]
    public async Task A_download_asked_for_straight_after_another_finished_really_downloads_and_is_not_handed_the_old_result()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                RommRom rom = new() { Id = 11, PlatformId = 1, PlatformSlug = "psx", FsName = "single.chd" };

                // A finished download stays listed until a background step takes it off, and on a Linux build machine the next request got
                // there first. How soon that step runs can't be steered from here, so the finished entry is put in the list by hand.
                cache.InFlight["rom:11"] = Task.FromResult(Path.Combine(_root, "the-old-result"));

                string path = await cache.EnsureRomAsync(rom, null, default);

                Assert.True(File.Exists(path), "the finished download's old result was handed out and nothing was downloaded");
            }
        }
    }

    [Fact]
    public void A_finished_download_is_taken_off_the_list_only_when_a_newer_one_has_not_taken_its_place()
    {
        CacheService cache = new(new AppPaths(_root), () => null);
        Task<string> finished = Task.FromResult("old");
        Task<string> running = new TaskCompletionSource<string>().Task;
        cache.InFlight["rom:11"] = running;

        cache.Forget("rom:11", finished);                       // the old one's late clean-up
        Assert.Same(running, cache.InFlight["rom:11"]);          // the newer download is still shared

        cache.Forget("rom:11", running);
        Assert.Empty(cache.InFlight);
    }

    [Fact]
    public async Task A_server_that_did_not_answer_is_not_waited_for_again_for_a_few_minutes_but_a_missing_game_does_not_count()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                RommApiClient? current = null;                      // not connected: the server is out of reach
                CacheService cache = new(paths, () => current);
                DateTime start = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
                RommRom rom = new() { Id = 173, PlatformId = 9, PlatformSlug = "xbox360", FsName = "Arcade Pinball" };

                Assert.False(await cache.RefreshFileListAsync(rom, TimeSpan.FromSeconds(3), default, start));
                current = client;                                    // it is back, but this start does not wait to find out
                Assert.False(await cache.RefreshFileListAsync(rom, TimeSpan.FromSeconds(3), default, start.AddMinutes(1)));
                Assert.True(await cache.RefreshFileListAsync(rom, TimeSpan.FromSeconds(3), default, start.AddMinutes(10)));

                CacheService other = new(paths, () => client);       // a game the server does not have says nothing about the server
                Assert.False(await other.RefreshFileListAsync(new RommRom { Id = 4040 }, TimeSpan.FromSeconds(3), default, start));
                Assert.True(await other.RefreshFileListAsync(rom, TimeSpan.FromSeconds(3), default, start));
            }
        }
    }

    [Fact]
    public async Task A_game_made_from_its_extra_content_is_downloaded_again_without_fetching_that_content_again_and_a_change_to_it_is_a_game_change()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                EmulatorManager manager = new(paths, new AppSettings());
                EmulatorRequirement xenia = new(EmulatorCatalog.ById("xenia")!, "xbox360", null, true);
                RommRom rom = new() { Id = 173, PlatformId = 9, PlatformSlug = "xbox360", FsName = "Arcade Pinball" };

                string path = await cache.EnsureRomAsync(rom, null, default);
                Assert.True(cache.MadeFromExtras(rom));
                Assert.Equal(1, server.ContentRequests);
                Assert.True((await manager.CheckContentAsync(xenia, rom, path, cache, default))!.IsEmpty);

                string again = await cache.ReplaceRomAsync(rom, null, default);
                Assert.True(XeniaLicense.IsArcadeGame(again));
                Assert.Equal(1, server.ContentRequests);             // the content that was there was kept, not fetched again

                File.WriteAllText(Path.Combine(cache.DlcDirectory(rom), "Game.zip"), "cut short");   // as if the server's copy had changed
                ContentChanges changes = (await manager.CheckContentAsync(xenia, rom, again, cache, default))!;
                Assert.True(changes.GameChanged);
                Assert.Equal("Game.zip", Assert.Single(changes.Items).Name);
            }
        }
    }
}
