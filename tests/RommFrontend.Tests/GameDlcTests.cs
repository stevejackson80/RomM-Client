using System.IO.Compression;
using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for game DLC.</summary>
public sealed class GameDlcTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-dlc-" + Guid.NewGuid().ToString("N"));
    private readonly string _dlc;
    private readonly string _install;
    private readonly LaunchContext _ctx;

    public GameDlcTests()
    {
        _dlc = Path.Combine(_root, "dlc");
        _install = Path.Combine(_root, "ppsspp");
        Directory.CreateDirectory(_dlc);
        Directory.CreateDirectory(_install);
        _ctx = new LaunchContext
        {
            ExePath = Path.Combine(_install, "PPSSPPWindows64.exe"), InstallDir = _install, ProcessEnvironment = new Dictionary<string, string>(),
            Host = EmulatorHost.Current, RomPath = "game.iso", PlatformSlug = "psp", BiosFiles = [], Paths = new AppPaths(_root),
        };
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static void Write(string path, string text = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string SaveData(string pack, string file = "PARAM.SFO") => Path.Combine(_install, "memstick", "PSP", "SAVEDATA", pack, file);
    private string GameDir(string pack, string file = "PARAM.PBP") => Path.Combine(_install, "memstick", "PSP", "GAME", pack, file);

    // ---- which files are content, and where they sat

    private static RommRomFile File_(string name, string? category, string? path = null, int id = 1) =>
        new() { Id = id, FileName = name, Category = category, FilePath = path, FileSizeBytes = 1 };

    [Fact]
    public void Only_files_in_the_dlc_category_are_downloadable_content()
    {
        RommRom rom = new() { Files = [File_("Game.iso", "game"), File_("Pack.zip", "dlc"), File_("Track.mp3", "soundtrack"), File_("Old.bin", null), File_("X", "DLC", id: 5)] };
        Assert.Equal(["Pack.zip", "X"], RomFiles.DlcFiles(rom).Select(f => f.FileName));
    }

    [Theory]
    [InlineData("roms/psp/Wipeout Pure/dlc", "PARAM.SFO", "PARAM.SFO")]
    [InlineData("roms/psp/Wipeout Pure/dlc/Pack 1", "PARAM.SFO", "Pack 1/PARAM.SFO")]
    [InlineData("roms/psp/Wipeout Pure/DLC/Pack 1/sub", "a.bin", "Pack 1/sub/a.bin")]
    [InlineData("roms\\psp\\Game\\dlc\\Pack", "a.bin", "Pack/a.bin")]
    [InlineData(null, "Pack.zip", "Pack.zip")]
    [InlineData("roms/psp/Game", "Pack.zip", "Pack.zip")]
    public void A_content_files_place_in_the_dlc_folder_is_kept(string? serverPath, string name, string expected) =>
        Assert.Equal(expected, RomFiles.DlcRelativePath(File_(name, "dlc", serverPath)));

    // ---- installing on the memory stick

    [Fact]
    public async Task A_pack_with_a_PARAM_SFO_goes_to_SAVEDATA_and_one_with_a_PARAM_PBP_to_GAME()
    {
        Write(Path.Combine(_dlc, "ULES00465DLC1", "PARAM.SFO"));
        Write(Path.Combine(_dlc, "ULES00465DLC1", "PI.WAD"), "wad");
        Write(Path.Combine(_dlc, "ULUS10001EXTRA", "PARAM.PBP"));

        await PpssppDlc.InstallAsync(_ctx, _dlc, default);

        Assert.True(File.Exists(SaveData("ULES00465DLC1")));
        Assert.True(File.Exists(SaveData("ULES00465DLC1", "PI.WAD")));
        Assert.True(File.Exists(GameDir("ULUS10001EXTRA")));
        Assert.False(Directory.Exists(Path.Combine(_install, "memstick", "PSP", "SAVEDATA", "ULUS10001EXTRA")));
    }

    [Fact]
    public async Task Packs_are_found_inside_a_wrapper_folder_and_inside_a_zip()
    {
        Write(Path.Combine(_dlc, "All the packs", "Pack A", "PARAM.SFO"));

        string staging = Path.Combine(_root, "zipsrc", "Pack B");
        Write(Path.Combine(staging, "PARAM.SFO"));
        Write(Path.Combine(staging, "PI.WAD"));
        ZipFile.CreateFromDirectory(Path.Combine(_root, "zipsrc"), Path.Combine(_dlc, "Pack B.zip"));

        await PpssppDlc.InstallAsync(_ctx, _dlc, default);

        Assert.True(File.Exists(SaveData("Pack A")));
        Assert.True(File.Exists(SaveData("Pack B")));
        Assert.True(File.Exists(SaveData("Pack B", "PI.WAD")));
        Assert.False(Directory.Exists(Path.Combine(_install, "memstick", "PSP", "SAVEDATA", "Pack B.zip")));
    }

    [Fact]
    public async Task Installing_again_changes_nothing_and_a_changed_pack_is_replaced()
    {
        Write(Path.Combine(_dlc, "Pack", "PARAM.SFO"), "one");
        await PpssppDlc.InstallAsync(_ctx, _dlc, default);
        DateTime first = File.GetLastWriteTimeUtc(SaveData("Pack"));

        File.SetLastWriteTimeUtc(SaveData("Pack"), first.AddHours(-1));   // would show if it were copied again
        await PpssppDlc.InstallAsync(_ctx, _dlc, default);
        Assert.Equal(first.AddHours(-1), File.GetLastWriteTimeUtc(SaveData("Pack")));

        Write(Path.Combine(_dlc, "Pack", "PARAM.SFO"), "a longer file");
        await PpssppDlc.InstallAsync(_ctx, _dlc, default);
        Assert.Equal("a longer file", File.ReadAllText(SaveData("Pack")));
    }

    [Fact]
    public async Task Files_that_are_not_a_pack_are_left_alone_and_a_missing_folder_is_fine()
    {
        Write(Path.Combine(_dlc, "readme.txt"));
        await PpssppDlc.InstallAsync(_ctx, _dlc, default);
        Assert.False(Directory.Exists(Path.Combine(_install, "memstick")));

        await PpssppDlc.InstallAsync(_ctx, Path.Combine(_root, "nope"), default);
    }

    [Fact]
    public async Task The_cache_downloads_each_content_file_into_its_pack_folder_once()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                RommRom rom = new()
                {
                    Id = 172, PlatformId = 5, PlatformSlug = "psp", FsName = "Wipeout Pure",
                    Files =
                    [
                        File_("Game.iso", "game", "roms/psp/Wipeout Pure", 1),
                        new RommRomFile { Id = 31, FileName = "PARAM.SFO", Category = "dlc", FilePath = "roms/psp/Wipeout Pure/dlc/Pack 1", FileSizeBytes = 5 },
                        new RommRomFile { Id = 32, FileName = "PI.WAD", Category = "dlc", FilePath = "roms/psp/Wipeout Pure/dlc/Pack 1", FileSizeBytes = 5 },
                    ],
                };

                string? dir = await cache.EnsureDlcAsync(rom, null, default);

                Assert.Equal(cache.DlcDirectory(rom), dir);
                Assert.Equal("DLC31", File.ReadAllText(Path.Combine(dir!, "Pack 1", "PARAM.SFO")));
                Assert.Equal("DLC32", File.ReadAllText(Path.Combine(dir!, "Pack 1", "PI.WAD")));
                Assert.Equal(2, server.ContentRequests);

                await cache.EnsureDlcAsync(rom, null, default);   // all there already: nothing is fetched
                Assert.Equal(2, server.ContentRequests);

                Assert.Null(await cache.EnsureDlcAsync(new RommRom { Id = 172, Files = [File_("Game.iso", "game")] }, null, default));   // a game with none
            }
        }
    }

    [Fact]
    public void PPSSPP_is_the_emulator_that_takes_downloadable_content()
    {
        Assert.NotNull(EmulatorCatalog.ById("ppsspp")!.InstallDlc);
        Assert.Null(EmulatorCatalog.ById("rpcs3")!.InstallDlc);
    }
}
