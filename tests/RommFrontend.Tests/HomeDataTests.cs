using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for home data.</summary>
public sealed class HomeDataTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-home-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();
    private readonly AppPaths _paths;
    private readonly RommApiClient _client;

    public HomeDataTests()
    {
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
        _client = new RommApiClient(_server.Url, "u", "p", false);
    }

    public void Dispose() { _client.Dispose(); _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    private async Task<LibrarySnapshot> SyncAsync() => await new LibraryService(_paths).SyncAsync(_client, null, default);

    [Fact]
    public async Task Sync_brings_in_the_servers_totals_suggestions_and_collections_and_keeps_them_offline()
    {
        LibrarySnapshot snap = await SyncAsync();

        Assert.Equal(6, snap.Stats!.Roms);
        Assert.Equal(123456789L, snap.Stats.TotalFilesizeBytes);
        Assert.Equal(3, snap.Recommendations.Count);
        Assert.Contains(snap.Collections, c => c.Kind == CollectionKind.Mine && c.Name == "Favourites");
        Assert.Contains(snap.Collections, c => c.Kind == CollectionKind.Genre && c.Name == "Platform");

        LibrarySnapshot reloaded = new LibraryService(_paths).LoadCached()!;
        Assert.Equal(6, reloaded.Stats!.Roms);
        Assert.Equal(snap.Collections.Count, reloaded.Collections.Count);
        Assert.Equal(3, reloaded.Recommendations.Count);
    }

    [Fact]
    public async Task The_save_and_state_counts_are_the_signed_in_users_not_the_whole_servers()
    {
        // The server's totals (SAVES = 2, STATES = 1 in the fake) cover everyone; this user has one save and no states.
        _server.Saves.Add(new FakeRommServer.StoredAsset { Id = 1, RomId = 1, FileName = "a.srm", Slot = "autosave", Emulator = "retroarch-x", Bytes = [1], Updated = DateTime.UtcNow });

        LibrarySnapshot snap = await SyncAsync();

        Assert.Equal(1, snap.Stats!.Saves);
        Assert.Equal(0, snap.Stats.States);
        Assert.Equal(6, snap.Stats.Roms);   // the rest of the totals are still the server's
    }

    [Fact]
    public async Task The_counts_can_be_refreshed_alone_after_a_game_uploaded_progress()
    {
        _server.Saves.Add(new FakeRommServer.StoredAsset { Id = 1, RomId = 1, FileName = "a.srm", Slot = "autosave", Emulator = "retroarch-x", Bytes = [1], Updated = DateTime.UtcNow });
        LibraryService lib = new(_paths);
        await lib.SyncAsync(_client, null, default);
        Assert.Equal(1, lib.Current!.Stats!.Saves);

        _server.Saves.Add(new FakeRommServer.StoredAsset { Id = 2, RomId = 2, FileName = "b.srm", Slot = "autosave", Emulator = "retroarch-x", Bytes = [2], Updated = DateTime.UtcNow });
        _server.States.Add(new FakeRommServer.StoredAsset { Id = 3, RomId = 2, FileName = "b.state.auto", Emulator = "retroarch-x", Bytes = [3], Updated = DateTime.UtcNow });
        await lib.RefreshSaveCountsAsync(_client, default);

        Assert.Equal(2, lib.Current.Stats!.Saves);
        Assert.Equal(1, lib.Current.Stats.States);
        Assert.Equal(2, new LibraryService(_paths).LoadCached()!.Stats!.Saves);   // and kept for next time
    }

    [Fact]
    public async Task When_the_users_own_lists_cannot_be_read_no_count_is_shown_rather_than_the_servers()
    {
        _server.StatsUnavailable = true;   // saves and states answer 403 as well
        LibraryService lib = new(_paths);
        await lib.SyncAsync(_client, null, default);
        lib.Current!.Stats = new RommStats { Saves = 99, States = 99 };

        await lib.RefreshHomeDataAsync(_client, default);

        Assert.Equal(0, lib.Current.Stats!.Saves);
    }

    [Fact]
    public async Task Collections_keep_their_kind_even_though_the_server_does_not_say_which_list_they_came_from()
    {
        LibrarySnapshot snap = await SyncAsync();
        Assert.Equal(CollectionKind.Franchise, snap.Collections.Single(c => c.Name == "Sonic").Kind);
        Assert.Equal("franchise:Sonic", snap.Collections.Single(c => c.Name == "Sonic").Key);
    }

    [Fact]
    public async Task Sections_follow_the_web_clients_order_and_hide_empty_ones()
    {
        LibrarySnapshot snap = await SyncAsync();
        IReadOnlyList<CollectionSection> sections = LibraryViews.Sections(snap);

        Assert.Equal(["My collections", "Genres", "Franchises"], sections.Select(s => s.Heading));   // no smart, company, mode or series
        Assert.DoesNotContain(sections.SelectMany(s => s.Collections), c => c.Name == "Nothing here");   // none of its games are in this library
    }

    [Fact]
    public async Task A_collections_games_are_the_ones_the_library_shows_each_once_and_in_name_order()
    {
        LibrarySnapshot snap = await SyncAsync();

        IReadOnlyList<RommRom> favourites = LibraryViews.Roms(snap, snap.Collections.Single(c => c.Name == "Favourites"));
        Assert.Equal(["Multi Disc", "Single"], favourites.Select(r => r.Title));                 // 999 is not in this library

        // Chakan has two files on the server (a save file and the game); the library folds them into one entry.
        IReadOnlyList<RommRom> platform = LibraryViews.Roms(snap, snap.Collections.Single(c => c.Name == "Platform"));
        Assert.Single(platform, r => r.Title == "Chakan");
    }

    [Fact]
    public async Task Recently_added_lists_the_newest_games_first()
    {
        LibrarySnapshot snap = await SyncAsync();
        IReadOnlyList<RommRom> recent = LibraryViews.RecentlyAdded(snap, 3);
        Assert.Equal(3, recent.Count);
        Assert.True(recent[0].CreatedAt >= recent[1].CreatedAt && recent[1].CreatedAt >= recent[2].CreatedAt);
        Assert.Equal("Chakan", recent[0].Title);                                                 // added on the 9th
    }

    [Fact]
    public async Task Recommended_skips_games_this_library_doesnt_have_and_explains_why()
    {
        LibrarySnapshot snap = await SyncAsync();
        IReadOnlyList<(RommRom Rom, RommRecommendation Recommendation)> picks = LibraryViews.Recommended(snap, 10);

        Assert.Equal([11, 12], picks.Select(p => p.Rom.Id));                                    // 999 is not here; the rest are best first
        Assert.Equal("Because of Multi Disc", picks[0].Recommendation.Why);
        Assert.Equal("Zelda", picks[1].Recommendation.Why);
    }

    [Fact]
    public async Task A_collection_list_that_half_failed_never_replaces_a_good_one()
    {
        LibrarySnapshot snap = await SyncAsync();
        int before = snap.Collections.Count;

        _server.FranchisesUnavailable = true;
        LibraryService lib = new(_paths);
        lib.LoadCached();
        await lib.RefreshHomeDataAsync(_client, default);

        Assert.Equal(before, lib.Current!.Collections.Count);                                    // still the complete list from before
        Assert.Contains(lib.Current.Collections, c => c.Name == "Sonic");
    }

    [Fact]
    public async Task A_first_sync_where_one_kind_of_collection_fails_still_keeps_all_the_others_and_says_which_failed()
    {
        // (A sync starts from a fresh library, so there is no earlier list to fall back on: all or nothing used to lose every collection.)
        _server.FranchisesUnavailable = true;
        List<string> notes = new();
        LibraryService lib = new(_paths) { Notes = notes.Add };

        LibrarySnapshot snap = await lib.SyncAsync(_client, null, default);

        Assert.Contains(snap.Collections, c => c.Kind == CollectionKind.Mine && c.Name == "Favourites");   // the player's own are not lost
        Assert.Contains(snap.Collections, c => c.Kind == CollectionKind.Genre && c.Name == "Platform");
        Assert.DoesNotContain(snap.Collections, c => c.Kind == CollectionKind.Franchise);                  // the one that failed has nothing to keep
        string note = Assert.Single(notes);
        Assert.Contains("franchise", note);
        Assert.Contains("500", note);
        Assert.Equal(snap.Collections.Count, new LibraryService(_paths).LoadCached()!.Collections.Count);    // and it is saved
    }

    [Fact]
    public async Task A_kind_that_fails_in_a_later_sync_keeps_what_the_library_had_for_it_while_the_rest_are_refreshed()
    {
        LibraryService lib = new(_paths);
        LibrarySnapshot first = await lib.SyncAsync(_client, null, default);
        Assert.Contains(first.Collections, c => c.Name == "Sonic");

        _server.FranchisesUnavailable = true;
        LibrarySnapshot second = await lib.SyncAsync(_client, null, default);

        Assert.Contains(second.Collections, c => c.Name == "Sonic");                                       // carried over from the earlier sync
        Assert.Contains(second.Collections, c => c.Name == "Favourites");
        Assert.Equal(first.Collections.Count, second.Collections.Count);
    }

    [Fact]
    public async Task A_kind_the_app_cannot_read_is_treated_like_one_that_failed_and_does_not_fail_the_sync()
    {
        _server.MalformedFranchises = true;                                                                // answers with something that is not a list
        List<string> notes = new();
        LibraryService lib = new(_paths) { Notes = notes.Add };

        LibrarySnapshot snap = await lib.SyncAsync(_client, null, default);

        Assert.Contains(snap.Collections, c => c.Name == "Favourites");
        Assert.Contains(notes, n => n.Contains("franchise"));
    }

    [Fact]
    public async Task The_sign_in_asks_for_permission_to_read_collections_so_a_server_that_requires_it_gives_them()
    {
        // As on a real RomM: without collections.read in the sign-in every collections request is answered 403, and the page stayed empty.
        _server.CollectionsNeedScope = true;
        List<string> notes = new();
        LibraryService lib = new(_paths) { Notes = notes.Add };

        LibrarySnapshot snap = await lib.SyncAsync(_client, null, default);

        Assert.Contains(snap.Collections, c => c.Kind == CollectionKind.Mine && c.Name == "Favourites");
        Assert.Contains(snap.Collections, c => c.Kind == CollectionKind.Franchise && c.Name == "Sonic");
        Assert.Empty(notes);
    }

    [Fact]
    public async Task A_server_that_does_not_know_the_collections_permission_still_signs_in_and_syncs()
    {
        _server.RejectCollectionsScope = true;
        LibraryService lib = new(_paths);

        LibrarySnapshot snap = await lib.SyncAsync(_client, null, default);

        Assert.NotEmpty(snap.Roms);                                                       // signed in after asking again without it
        Assert.Contains(snap.Collections, c => c.Name == "Favourites");
    }

    [Fact]
    public async Task A_sign_in_that_lacks_the_permission_is_noted_for_every_kind_rather_than_silently_empty()
    {
        _server.CollectionsNeedScope = true;
        _server.RejectCollectionsScope = true;                                            // it needs the permission but will not give it: the worst case
        List<string> notes = new();
        LibraryService lib = new(_paths) { Notes = notes.Add };

        LibrarySnapshot snap = await lib.SyncAsync(_client, null, default);

        Assert.NotEmpty(snap.Roms);
        Assert.Empty(snap.Collections);
        Assert.Equal(CollectionKind.All.Count, notes.Count);
        Assert.All(notes, n => Assert.Contains("403", n));
    }

    [Fact]
    public async Task A_refusal_of_every_collection_is_explained_as_a_missing_permission_and_kept_with_the_library()
    {
        _server.CollectionsNeedScope = true;
        _server.RejectCollectionsScope = true;                                            // every collections request is answered 403
        LibrarySnapshot snap = await new LibraryService(_paths).SyncAsync(_client, null, default);

        Assert.Empty(snap.Collections);
        Assert.Contains("403", snap.CollectionsProblem);
        Assert.Contains("collections.read", snap.CollectionsProblem);
        Assert.Equal(snap.CollectionsProblem, new LibraryService(_paths).LoadCached()!.CollectionsProblem);   // still there when the app is reopened offline
    }

    [Fact]
    public async Task One_kind_that_fails_is_named_and_a_healthy_sync_has_no_problem()
    {
        _server.FranchisesUnavailable = true;
        LibrarySnapshot partial = await new LibraryService(_paths).SyncAsync(_client, null, default);
        Assert.Contains("franchise", partial.CollectionsProblem);
        Assert.NotEmpty(partial.Collections);                                              // the rest are still shown

        _server.FranchisesUnavailable = false;
        LibrarySnapshot healthy = await new LibraryService(_paths).SyncAsync(_client, null, default);
        Assert.Null(healthy.CollectionsProblem);
    }

    [Fact]
    public async Task A_server_without_these_endpoints_still_syncs_the_library()
    {
        _server.StatsUnavailable = true;
        LibrarySnapshot snap = await SyncAsync();
        Assert.NotEmpty(snap.Roms);
    }

    [Fact]
    public void Collection_headings_are_named_like_the_web_client()
    {
        Assert.Equal("Game modes", CollectionKind.Heading(CollectionKind.Mode));
        Assert.Equal("Companies", CollectionKind.Heading(CollectionKind.Company));
    }
}
