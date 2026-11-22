using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class LibraryGroupingTests
{
    private static RommRom R(int id, string file, int? ss = null, int platform = 1, int? igdb = null) => new()
    {
        Id = id, PlatformId = platform, FsName = file, FsExtension = Path.GetExtension(file).TrimStart('.'), SsId = ss, IgdbId = igdb,
    };

    // ---- the real cases from the library ----

    [Fact]
    public void Save_state_next_to_a_rom_does_not_show_the_game_twice()
    {
        List<RommRom> shown = LibraryGrouping.Apply([R(159, "Chakan - The Forever Man.SMD", ss: 133), R(160, "Chakan - The Forever Man.gs0", ss: 133)]);
        Assert.Equal([159], shown.Select(r => r.Id));
        Assert.Empty(shown[0].AlternateVersions);
    }

    [Fact]
    public void Battery_save_is_hidden_and_the_real_rom_is_kept()
    {
        List<RommRom> shown = LibraryGrouping.Apply([R(178, "Sonic the Hedgehog 3.SMD", ss: 1187), R(179, "Sonic the Hedgehog 3.srm", ss: 1187)]);
        Assert.Equal([178], shown.Select(r => r.Id));
    }

    [Fact]
    public void Alternate_version_is_folded_under_the_base_game_and_stays_reachable()
    {
        // "Sonic the Hedgehog FM" comes first on the server but is the variant: the plainer name is the base game.
        List<RommRom> shown = LibraryGrouping.Apply([R(95, "Sonic the Hedgehog FM.SMS", ss: 7), R(96, "Sonic the Hedgehog.SMS", ss: 7)]);

        RommRom game = Assert.Single(shown);
        Assert.Equal(96, game.Id);
        Assert.Equal([95], game.AlternateVersions.Select(r => r.Id));
    }

    [Fact]
    public void A_lone_save_file_is_not_a_game()
    {
        Assert.Empty(LibraryGrouping.Apply([R(129, "Super Mario Advance.sav")]));
    }

    // ---- rules ----

    [Fact]
    public void Different_platforms_never_merge_even_with_the_same_metadata_id()
    {
        List<RommRom> shown = LibraryGrouping.Apply([R(1, "Tetris.gb", ss: 5, platform: 1), R(2, "Tetris.nes", ss: 5, platform: 2)]);
        Assert.Equal(2, shown.Count);
    }

    [Fact]
    public void Ids_from_different_providers_do_not_collide()
    {
        List<RommRom> shown = LibraryGrouping.Apply([R(1, "A.smd", ss: 42), R(2, "B.smd", igdb: 42)]);
        Assert.Equal(2, shown.Count);
    }

    [Fact]
    public void Games_without_any_metadata_are_never_grouped()
    {
        List<RommRom> shown = LibraryGrouping.Apply([R(1, "Game.smd"), R(2, "Game.bin")]);
        Assert.Equal(2, shown.Count);
    }

    [Fact]
    public void Original_server_order_is_preserved()
    {
        List<RommRom> shown = LibraryGrouping.Apply([R(3, "C.smd"), R(1, "A.smd", ss: 1), R(2, "B.smd"), R(4, "A2 hack.smd", ss: 1)]);
        Assert.Equal([3, 1, 2], shown.Select(r => r.Id));
    }

    [Fact]
    public void Running_it_again_on_the_same_objects_gives_the_same_result()
    {
        List<RommRom> input = new() { R(95, "Sonic FM.SMS", ss: 7), R(96, "Sonic.SMS", ss: 7) };
        Assert.Single(LibraryGrouping.Apply(input));
        List<RommRom> again = LibraryGrouping.Apply(input);
        Assert.Single(again);
        Assert.Single(again[0].AlternateVersions);
    }

    [Fact]
    public void All_roms_includes_the_folded_versions_so_history_and_lookups_still_resolve()
    {
        LibrarySnapshot snap = new() { Roms = LibraryGrouping.Apply([R(95, "Sonic FM.SMS", ss: 7), R(96, "Sonic.SMS", ss: 7)]) };
        Assert.Equal([96, 95], snap.AllRoms.Select(r => r.Id));
    }

    [Theory]
    [InlineData("game.gs0", true)] [InlineData("game.GS9", true)] [InlineData("game.srm", true)] [InlineData("game.sav", true)]
    [InlineData("game.state", true)] [InlineData("game.state12", true)] [InlineData("game.st3", true)] [InlineData("game.dsv", true)]
    [InlineData("game.smd", false)] [InlineData("game.gba", false)] [InlineData("game.chd", false)] [InlineData("game.iso", false)]
    [InlineData("game.sfc", false)] [InlineData("Road Rash", false)] [InlineData("game.gs", false)] [InlineData("game.state2x", false)]
    public void Save_and_state_files_are_recognised_by_extension(string file, bool expected) =>
        Assert.Equal(expected, LibraryGrouping.IsSaveOrState(new RommRom { FsName = file, FsExtension = null }));

    [Fact]
    public void Server_supplied_extension_wins_over_the_file_name()
    {
        Assert.True(LibraryGrouping.IsSaveOrState(new RommRom { FsName = "weird name", FsExtension = "srm" }));
    }
}

public sealed class SyncTidyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-tidy-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();

    public void Dispose() { _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public async Task Sync_shows_chakan_once_and_hides_its_save_state()
    {
        AppPaths paths = new(_root); paths.EnsureCreated();
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {

            LibrarySnapshot snap = await new RommFrontend.Core.Storage.LibraryService(paths).SyncAsync(client, null, default);

            List<RommRom> chakan = snap.Roms.Where(r => r.Title == "Chakan").ToList();
            Assert.Single(chakan);
            Assert.EndsWith(".SMD", chakan[0].FsName);
            Assert.DoesNotContain(snap.AllRoms, r => r.FsName.EndsWith(".gs0"));

            // The tidy-up is what gets saved, so it also holds offline and after a restart.
            LibrarySnapshot reloaded = new RommFrontend.Core.Storage.LibraryService(paths).LoadCached()!;
            Assert.Single(reloaded.Roms, r => r.Title == "Chakan");
        }
    }
}
