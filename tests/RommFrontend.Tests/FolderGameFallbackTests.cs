using RommFrontend.Core.Api;
using RommFrontend.Core.Library;

namespace RommFrontend.Tests;

/// <summary>Tests for folder game fallback.</summary>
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
