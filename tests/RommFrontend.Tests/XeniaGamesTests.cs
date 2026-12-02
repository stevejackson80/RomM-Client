using System.IO.Compression;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for what Xenia is given to start: a ZIP is unpacked, and a playlist gives way to default.xex.</summary>
public sealed class XeniaGamesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-games-" + Guid.NewGuid().ToString("N"));

    public XeniaGamesTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private LaunchContext Context(string rom) => new()
    {
        RomPath = rom, InstallDir = Path.Combine(_root, "xenia"), ExePath = Path.Combine(_root, "xenia", "xenia_canary.exe"), PlatformSlug = "xbox360",
        BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")),
    };

    [Fact]
    public void A_playlist_beside_a_default_xex_gives_way_to_the_xex_and_anything_else_is_left_alone()
    {
        string content = Path.Combine(_root, "content");
        Directory.CreateDirectory(content);
        File.WriteAllText(Path.Combine(content, "Castlevania HD.m3u"), "a.png\n");
        File.WriteAllText(Path.Combine(content, "Default.XEX"), "XEX2");
        Assert.Equal(Path.Combine(content, "Default.XEX"), XeniaGames.Resolve(Path.Combine(content, "Castlevania HD.m3u")));

        string iso = Path.Combine(content, "Game.iso");
        Assert.Equal(iso, XeniaGames.Resolve(iso));

        string lonely = Path.Combine(_root, "other", "Game.m3u");
        Directory.CreateDirectory(Path.GetDirectoryName(lonely)!);
        File.WriteAllText(lonely, "x");
        Assert.Equal(lonely, XeniaGames.Resolve(lonely));   // no default.xex beside it: unchanged
    }

    [Fact]
    public async Task A_zip_holding_an_arcade_package_is_unpacked_to_the_package_and_the_zip_goes()
    {
        string zip = Path.Combine(_root, "Game.zip");
        File.WriteAllBytes(zip, FakeRommServer.ArcadeGameZip);

        Assert.Equal(zip, XeniaGames.Resolve(zip));            // not unpacked yet
        await XeniaGames.PrepareAsync(Context(zip), null, default);

        Assert.False(File.Exists(zip));
        string resolved = XeniaGames.Resolve(zip);
        Assert.NotEqual(zip, resolved);
        Assert.True(File.Exists(resolved));
        Assert.True(XeniaLicense.IsArcadeGame(resolved));
    }

    [Fact]
    public async Task A_zip_of_an_unpacked_game_is_unpacked_whole_and_its_default_xex_is_what_starts()
    {
        string zip = Path.Combine(_root, "Hexic.zip");
        using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (StreamWriter w = new(archive.CreateEntry("Hexic HD/default.xex").Open())) { w.Write("XEX2"); }
            using (StreamWriter w = new(archive.CreateEntry("Hexic HD/ArcadeInfo.xml").Open())) { w.Write("<ArcadeInfo />"); }
        }

        await XeniaGames.PrepareAsync(Context(zip), null, default);

        string resolved = XeniaGames.Resolve(zip);
        Assert.Equal("default.xex", Path.GetFileName(resolved));
        Assert.True(XeniaLicense.IsArcadeGame(resolved));      // its ArcadeInfo.xml sits beside it
    }

    [Fact]
    public async Task A_game_that_is_not_a_zip_needs_nothing_unpacked()
    {
        string iso = Path.Combine(_root, "Game.iso");
        File.WriteAllText(iso, "x");
        await XeniaGames.PrepareAsync(Context(iso), null, default);
        Assert.True(File.Exists(iso));
        Assert.False(Directory.Exists(XeniaGames.ExtractedFolder(iso)));
    }

    [Fact]
    public void A_playlist_finds_a_default_xex_in_a_folder_below_it()
    {
        string content = Path.Combine(_root, "content");
        Directory.CreateDirectory(Path.Combine(content, "Game"));
        File.WriteAllText(Path.Combine(content, "Game.m3u"), "x");
        File.WriteAllText(Path.Combine(content, "Game", "default.xex"), "XEX2");

        Assert.Equal(Path.Combine(content, "Game", "default.xex"), XeniaGames.Resolve(Path.Combine(content, "Game.m3u")));
    }

    [Fact]
    public async Task A_zip_with_nothing_xenia_can_start_is_kept_and_the_message_says_so()
    {
        string zip = Path.Combine(_root, "Notes.zip");
        using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (StreamWriter w = new(archive.CreateEntry("readme.txt").Open())) { w.Write("nothing to start here"); }
        }

        InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => XeniaGames.PrepareAsync(Context(zip), null, default));

        Assert.Contains("Notes.zip", ex.Message);
        Assert.Contains("default.xex", ex.Message);
        Assert.True(File.Exists(zip));                                           // not deleted
        Assert.False(Directory.Exists(XeniaGames.ExtractedFolder(zip)));
        Assert.False(Directory.Exists(XeniaGames.ExtractedFolder(zip) + ".partial"));
    }

    [Fact]
    public void An_unpacked_folder_with_only_small_files_has_nothing_to_start()
    {
        string folder = Path.Combine(_root, "game");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "small");
        Assert.Null(XeniaGames.BootPath(folder));
    }

    [Fact]
    public async Task A_game_folder_left_with_nothing_to_start_and_no_zip_says_so_instead_of_leaving_xenia_to_fail()
    {
        string zip = Path.Combine(_root, "Gone.zip");                            // already unpacked and removed
        Directory.CreateDirectory(XeniaGames.ExtractedFolder(zip));
        File.WriteAllText(Path.Combine(XeniaGames.ExtractedFolder(zip), "notes.txt"), "small");

        InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => XeniaGames.PrepareAsync(Context(zip), null, default));

        Assert.Contains("Gone.zip", ex.Message);
        Assert.Contains("default.xex", ex.Message);
    }
}
