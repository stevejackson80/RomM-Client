using RommFrontend.Core.Api;
using RommFrontend.Core.Library;

namespace RommFrontend.Tests;

public sealed class RomFilesTests
{
    private static RommRomFile F(int id, string name, string? cat) => new() { Id = id, FileName = name, Category = cat };

    private static RommRom RoadRash() => new()
    {
        Id = 170, FsName = "Road Rash", HasNestedSingleFile = true, HasSoundtrack = true,
        Files = [F(168, "Road Rash.SMD", "game"), F(221, "Road Rash.mp3", "soundtrack")],
    };

    [Fact]
    public void Folder_game_with_a_soundtrack_downloads_only_the_game_file_itself()
    {
        DownloadPlan plan = RomFiles.PlanDownload(RoadRash());
        Assert.Equal([168], plan.FileIds);
        Assert.False(plan.IsArchive);                 // the .SMD, not a zip containing the mp3
        Assert.Equal("Road Rash.SMD", plan.LocalName); // keeps its extension so emulators recognise it
        Assert.Equal("Road Rash.SMD", plan.ContentName);
    }

    [Fact]
    public void Multi_file_game_with_extras_requests_just_its_game_files_as_an_archive()
    {
        RommRom rom = new()
        {
            Id = 1, FsName = "Game", HasMultipleFiles = true,
            Files = [F(1, "g.cue", "game"), F(2, "g.bin", "game"), F(3, "manual.pdf", "manual"), F(4, "ost.flac", "soundtrack")],
        };
        DownloadPlan plan = RomFiles.PlanDownload(rom);
        Assert.Equal([1, 2], plan.FileIds);
        Assert.True(plan.IsArchive);
        Assert.Equal("_download.zip", plan.LocalName);
    }

    [Fact]
    public void Plain_single_file_uses_the_default_download()
    {
        RommRom rom = new() { Id = 5, FsName = "Zelda.sfc", HasSimpleSingleFile = true, Files = [F(9, "Zelda.sfc", "game")] };
        DownloadPlan plan = RomFiles.PlanDownload(rom);
        Assert.Null(plan.FileIds);
        Assert.False(plan.IsArchive);
        Assert.Equal("Zelda.sfc", plan.LocalName);
    }

    [Fact]
    public void Unknown_file_list_falls_back_to_the_default_download()
    {
        DownloadPlan plan = RomFiles.PlanDownload(new RommRom { Id = 7, FsName = "Mystery.bin" });
        Assert.Null(plan.FileIds);
        Assert.Equal("Mystery.bin", plan.ContentName);
    }

    [Fact]
    public void Uncategorised_files_count_as_game_files()
    {
        RommRom rom = new() { Id = 2, FsName = "Old", Files = [F(1, "a.bin", null), F(2, "b.bin", "")] };
        Assert.Equal(2, RomFiles.GameFiles(rom).Count);
        Assert.Null(RomFiles.PlanDownload(rom).FileIds); // no extras: whole package
    }

    [Fact]
    public void Soundtrack_tracks_come_back_in_name_order_and_only_soundtrack_files()
    {
        RommRom rom = new() { Files = [F(1, "02 Menu.mp3", "soundtrack"), F(2, "01 Intro.mp3", "soundtrack"), F(3, "game.smd", "game")] };
        Assert.Equal(["01 Intro.mp3", "02 Menu.mp3"], RomFiles.Soundtrack(rom).Select(f => f.FileName));
    }

    [Theory]
    [InlineData(true, false, false, true)]   // nested folder, details not fetched yet
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]   // list says it has a soundtrack
    [InlineData(false, false, false, false)] // plain single file: nothing more to learn
    public void Details_are_only_fetched_when_extras_may_exist(bool nested, bool multi, bool soundtrack, bool expected) =>
        Assert.Equal(expected, RomFiles.NeedsFileDetails(new RommRom { HasNestedSingleFile = nested, HasMultipleFiles = multi, HasSoundtrack = soundtrack }));

    [Fact]
    public void Details_are_not_refetched_once_known() => Assert.False(RomFiles.NeedsFileDetails(RoadRash()));

    [Theory]
    [InlineData("track.mp3", true)]
    [InlineData("TRACK.FLAC", true)]
    [InlineData("game.smd", false)]
    [InlineData("noext", false)]
    public void Audio_files_are_recognised_by_extension(string name, bool expected) => Assert.Equal(expected, RomFiles.IsAudio(name));
}

public sealed class FolderGameFallbackTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-launch-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Folder_game_with_unreadable_file_list_is_treated_as_the_zip_the_server_sends()
    {
        DownloadPlan plan = RomFiles.PlanDownload(new RommRom { Id = 1, FsName = "Road Rash", HasNestedSingleFile = true });
        Assert.True(plan.IsArchive);
        Assert.Null(plan.FileIds);
    }

    [Fact]
    public void Launch_guess_never_picks_the_soundtrack_over_a_smaller_cartridge_rom()
    {
        string content = Path.Combine(_dir, "content");
        Directory.CreateDirectory(Path.Combine(content, "soundtrack"));
        File.WriteAllBytes(Path.Combine(content, "Road Rash.SMD"), new byte[512]);
        File.WriteAllBytes(Path.Combine(content, "soundtrack", "Road Rash.mp3"), new byte[50_000]); // much bigger
        File.WriteAllBytes(Path.Combine(content, "manual.pdf"), new byte[9_000]);

        string launch = RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(new RommRom { FsName = "Road Rash" }, _dir);

        Assert.EndsWith("Road Rash.SMD", launch);
    }

    [Fact]
    public void A_playlist_of_one_disc_launches_that_disc_and_a_playlist_of_several_stays_a_playlist()
    {
        string content = Path.Combine(_dir, "content");
        Directory.CreateDirectory(content);
        File.WriteAllText(Path.Combine(content, "Lords of Thunder.cue"), "FILE \"Lords of Thunder (Track 01).bin\" BINARY");
        File.WriteAllBytes(Path.Combine(content, "Lords of Thunder (Track 01).bin"), new byte[16]);
        File.WriteAllText(Path.Combine(content, "Lords of Thunder.m3u"), "Lords of Thunder.cue");   // the playlist RomM adds to the zip of a multi-file game (a .cue and its .bin files on the server), with no end of line
        RommRom rom = new() { FsName = "Lords of Thunder" };

        Assert.EndsWith("Lords of Thunder.cue", RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(rom, _dir));   // not the playlist, which Beetle PCE cannot open

        File.WriteAllText(Path.Combine(content, "Disc 2.cue"), "x");
        File.WriteAllText(Path.Combine(content, "Lords of Thunder.m3u"), "# discs\r\nLords of Thunder.cue\r\nDisc 2.cue\r\n");
        Assert.EndsWith("Lords of Thunder.m3u", RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(rom, _dir));   // two discs: the playlist is needed

        File.WriteAllText(Path.Combine(content, "Lords of Thunder.m3u"), "Missing.cue");
        Assert.EndsWith("Lords of Thunder.m3u", RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(rom, _dir));   // a disc that is not there: left as it is

        File.WriteAllText(Path.Combine(content, "Lords of Thunder.m3u"), @"..\outside.cue");
        File.WriteAllText(Path.Combine(_dir, "outside.cue"), "x");
        Assert.EndsWith("Lords of Thunder.m3u", RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(rom, _dir));   // never a file outside the game's folder
    }

    [Fact]
    public void A_playlist_that_lists_the_files_of_one_disc_launches_the_cue_and_one_that_lists_several_discs_stays_a_playlist()
    {
        string content = Path.Combine(_dir, "content");
        Directory.CreateDirectory(content);
        RommRom rom = new() { FsName = "The Need for Speed" };
        // The 3DO game from the issue: RomM's playlist names the .cue and the .iso it points to, which are one disc.
        File.WriteAllText(Path.Combine(content, "The Need for Speed.cue"), "CATALOG 0000000000000\nFILE \"The Need for Speed.iso\" BINARY\n  TRACK 01 MODE1/2048\n    INDEX 01 00:00:00\n");
        File.WriteAllBytes(Path.Combine(content, "The Need for Speed.iso"), new byte[16]);
        File.WriteAllText(Path.Combine(content, "The Need for Speed.m3u"), "The Need for Speed.cue\nThe Need for Speed.iso");
        Assert.EndsWith("The Need for Speed.cue", RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(rom, _dir));

        // A .cue with several track files, all listed, is still one disc; the files need not be named like the .cue.
        File.WriteAllText(Path.Combine(content, "The Need for Speed.cue"), "FILE \"track1.bin\" BINARY\nFILE \"track2.bin\" BINARY\n");
        File.WriteAllBytes(Path.Combine(content, "track1.bin"), new byte[16]);
        File.WriteAllBytes(Path.Combine(content, "track2.bin"), new byte[16]);
        File.WriteAllText(Path.Combine(content, "The Need for Speed.m3u"), "The Need for Speed.cue\ntrack1.bin\ntrack2.bin\n");
        Assert.EndsWith("The Need for Speed.cue", RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(rom, _dir));

        // Two discs, each with its track listed: the playlist is needed.
        File.WriteAllText(Path.Combine(content, "Disc 2.cue"), "FILE \"disc2.bin\" BINARY\n");
        File.WriteAllBytes(Path.Combine(content, "disc2.bin"), new byte[16]);
        File.WriteAllText(Path.Combine(content, "The Need for Speed.m3u"), "The Need for Speed.cue\ntrack1.bin\ntrack2.bin\nDisc 2.cue\ndisc2.bin\n");
        Assert.EndsWith("The Need for Speed.m3u", RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(rom, _dir));
    }

    [Fact]
    public void Single_downloaded_file_launches_by_the_name_recorded_at_download_time()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, ".launch"), "Road Rash.SMD");
        string launch = RommFrontend.Core.Storage.CacheService.ResolveLaunchFile(new RommRom { FsName = "Road Rash" }, _dir);
        Assert.Equal(Path.Combine(_dir, "Road Rash.SMD"), launch);
    }
}

public sealed class GameSizeTests
{
    private static RommRomFile F(int id, string name, string cat, long size) => new() { Id = id, FileName = name, Category = cat, FileSizeBytes = size };

    [Fact]
    public void Folder_game_reports_the_size_of_the_game_not_the_soundtrack_beside_it()
    {
        RommRom rom = new() { FsSizeBytes = 12_214_673, Files = [F(1, "Road Rash.SMD", "game", 524_288), F(2, "Road Rash.mp3", "soundtrack", 11_690_385)] };
        Assert.Equal(524_288, RomFiles.GameSizeBytes(rom));
    }

    [Fact]
    public void Plain_game_and_unknown_file_lists_use_the_server_size()
    {
        Assert.Equal(1000, RomFiles.GameSizeBytes(new RommRom { FsSizeBytes = 1000 }));
        Assert.Equal(2000, RomFiles.GameSizeBytes(new RommRom { FsSizeBytes = 2000, Files = [F(1, "a.sfc", "game", 2000)] }));
    }

    [Fact]
    public void Multi_file_game_sums_all_its_game_files()
    {
        RommRom rom = new() { FsSizeBytes = 99, Files = [F(1, "a.cue", "game", 1), F(2, "a.bin", "game", 700), F(3, "m.pdf", "manual", 50)] };
        Assert.Equal(701, RomFiles.GameSizeBytes(rom));
    }
}
