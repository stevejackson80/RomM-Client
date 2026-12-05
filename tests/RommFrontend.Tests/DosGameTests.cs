using System.IO.Compression;
using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>
/// DOS games in DOSBox Pure: a GOG game kept in one folder of its ZIP is started with that folder as drive C:, and RetroArch hands
/// DOSBox Pure the whole keyboard.
/// </summary>
public sealed class DosGameTests : IDisposable
{
    /// <summary>GOG's DOSBox setup for Dungeon Keeper, cut down to what matters: it mounts the game's own folder as C: and the CD as D:.</summary>
    private const string GogConf = "[sdl]\r\nfullscreen=TRUE\r\n\r\n[autoexec]\r\n@echo off\r\nMount C \".\\\"\r\nC:\\\r\ncd CD\r\nimgmount D GAME.INS -t iso -fs iso\r\ncd ..\r\nKEEPER.exe\r\nexit\r\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-dos-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;
    private readonly EmulatorManager _manager;
    private readonly string _exe;

    /// <summary>Makes a data folder with a stand-in RetroArch to build launches against.</summary>
    public DosGameTests()
    {
        _paths = new(Path.Combine(_root, ".local", "data"));   // a dotted folder above the cache, as "~/.local" on Linux
        _paths.EnsureCreated();
        _manager = new(_paths, new AppSettings(), EmulatorHost.Windows);
        string install = _manager.InstallDir(EmulatorCatalog.RetroArch);
        _exe = Path.Combine(install, "retroarch.exe");
        Directory.CreateDirectory(Path.Combine(install, "cores"));
        File.WriteAllText(_exe, "exe");
    }

    /// <summary>Removes the test's folder.</summary>
    public void Dispose() { try { Directory.Delete(_root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    /// <summary>The file name of the resume point the app syncs for this download.</summary>
    private string AutoState(string zip) =>
        _manager.SaveItemsFor(Dos(), zip, 314).Select(i => Path.GetFileName(i.LocalPath)).Single(n => n.EndsWith(".state.auto", StringComparison.Ordinal));

    /// <summary>A DOS game in RetroArch with DOSBox Pure, the platform's core.</summary>
    private static EmulatorRequirement Dos() => new(EmulatorCatalog.RetroArch, "dos", "dosbox_pure_libretro", true);

    /// <summary>Makes a downloaded game's ZIP, where the cache keeps it, from (path in the ZIP, text) pairs.</summary>
    private string Zip(params (string Name, string Text)[] files) => ZipAt(Path.Combine(_paths.Roms, "dos", "314"), files);

    /// <summary>Makes "Dungeon Keeper.zip" in <paramref name="dir"/> from (path in the ZIP, text) pairs.</summary>
    private static string ZipAt(string dir, params (string Name, string Text)[] files)
    {
        Directory.CreateDirectory(dir);
        string zip = Path.Combine(dir, "Dungeon Keeper.zip");
        using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach ((string name, string text) in files)
            {
                using (StreamWriter writer = new(archive.CreateEntry(name).Open()))
                {
                    writer.Write(text);
                }
            }
        }
        return zip;
    }

    /// <summary>What RetroArch is told to load for this download: the last quoted argument of its command line.</summary>
    private string GameArgument(string romPath)
    {
        LaunchContext ctx = _manager.BuildContext(Dos(), _exe, romPath, [], 314);
        string args = EmulatorCatalog.RetroArch.BuildArguments(ctx);
        return args[(args.TrimEnd('"').LastIndexOf('"') + 1)..].TrimEnd('"');   // the last quoted argument: what RetroArch loads
    }

    [Fact]
    public async Task A_GOG_game_kept_in_one_folder_is_started_with_that_folder_as_drive_C()
    {
        string zip = Zip(("Dungeon Keeper/KEEPER.EXE", "exe"), ("Dungeon Keeper/KEEPER.CFG", "INSTALL_PATH=C:\\"), ("Dungeon Keeper/KEEPER.conf", GogConf),
            ("Dungeon Keeper/CD/GAME.INS", "FILE \"game.gog\" BINARY"), ("Dungeon Keeper/DATA/MAIN.DAT", "data"));

        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);

        string folder = GameArgument(zip);
        Assert.Equal("Dungeon Keeper.dos", Path.GetFileName(folder));
        Assert.Equal("exe", File.ReadAllText(Path.Combine(folder, "KEEPER.EXE")));   // at the top, so it is C:\KEEPER.EXE as GOG has it
        Assert.True(File.Exists(Path.Combine(folder, "CD", "GAME.INS")));   // DOSBox Pure finds the CD image in the folder, as in a ZIP
        Assert.True(File.Exists(Path.Combine(folder, "DATA", "MAIN.DAT")));
        Assert.Equal("Dungeon Keeper.state.auto", AutoState(zip));
    }

    [Fact]
    public async Task RetroArch_names_the_saves_of_an_unpacked_game_as_the_app_syncs_them()
    {
        // The test's data folder sits under ".local", as the app's does on Linux: a dot in a folder above the game.
        string zip = Zip(("Dungeon Keeper/KEEPER.EXE", "exe"), ("Dungeon Keeper/KEEPER.conf", GogConf));
        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);
        string folder = GameArgument(zip);
        Assert.NotEqual(zip, folder);
        Assert.Contains(Path.DirectorySeparatorChar + ".local" + Path.DirectorySeparatorChar, folder);

        // RetroArch's rule (runloop.c, runloop_path_set_basename): cut the whole path at its last dot, then take the file name.
        string cut = folder[..folder.LastIndexOf('.')];
        string retroArchName = cut[(cut.LastIndexOfAny(['/', '\\']) + 1)..];
        Assert.Equal(retroArchName + ".state.auto", AutoState(zip));
    }

    [Fact]
    public void The_space_check_says_whether_a_game_fits_on_its_drive()
    {
        Assert.True(DosGames.Fits(_root, 1));
        Assert.False(DosGames.Fits(_root, long.MaxValue / 2));   // more than any drive holds: the ZIP is started instead
    }

    [Theory]
    [InlineData("/home/player/.local", "/home", true)]
    [InlineData("/home", "/home", true)]
    [InlineData("/homework/player", "/home", false)]   // a Linux mount's root has no closing "/"
    [InlineData("/home/player", "/", true)]
    public void A_folder_is_on_a_drive_only_when_it_is_inside_its_root(string path, string root, bool under) =>
        Assert.Equal(under, DosGames.IsUnder(path.Replace('/', Path.DirectorySeparatorChar), root.Replace('/', Path.DirectorySeparatorChar), StringComparison.Ordinal));

    [Theory]
    [InlineData("Dungeon Keeper", true)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    [InlineData("C:", false)]
    [InlineData("a:b", false)]
    [InlineData("", false)]
    public void Only_a_plain_folder_name_in_a_ZIP_is_unpacked_as_the_game(string name, bool plain) =>
        Assert.Equal(plain, DosGames.IsPlainName(name));

    [Theory]
    [InlineData("")]
    [InlineData("Games/DOS")]   // two folders below "content"
    public async Task A_GOG_ZIP_from_a_folder_download_is_unpacked_outside_the_folder_the_cache_picks_the_game_from(string below)
    {
        // RomM kept the game as a folder (the ZIP and a readme), so the cache unpacked that folder into "content".
        string zip = Zip(("Dungeon Keeper/KEEPER.EXE", "exe"), ("Dungeon Keeper/KEEPER.conf", GogConf), ("Dungeon Keeper/CD/GAME.CUE", "FILE \"game.gog\" BINARY"));
        string romDir = Path.GetDirectoryName(zip)!;
        string originalZip = Path.Combine(romDir, "content", below.Replace('/', Path.DirectorySeparatorChar), "Dungeon Keeper.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(originalZip)!);
        File.Move(zip, originalZip);
        File.WriteAllText(Path.Combine(romDir, "content", "readme.txt"), "read me");

        Assert.Equal(originalZip, CacheService.ResolveLaunchFile(new RommRom { FsName = "Dungeon Keeper" }, romDir));
        await _manager.PrepareRomAsync(Dos(), originalZip, [], null, default, 314);

        Assert.Equal(originalZip, CacheService.ResolveLaunchFile(new RommRom { FsName = "Dungeon Keeper" }, romDir));   // still the ZIP, not GAME.CUE
        Assert.Equal(Path.Combine(romDir, "unpacked", "Dungeon Keeper.dos"), GameArgument(originalZip));
    }

    [Fact]
    public async Task A_GOG_ZIP_that_cannot_be_unpacked_is_started_as_it_is()
    {
        // An entry that leaves the folder: the cache's unpacking refuses it part-way through.
        string zip = Zip(("Dungeon Keeper/KEEPER.EXE", "exe"), ("Dungeon Keeper/KEEPER.conf", GogConf), ("Dungeon Keeper/../../escape.txt", "x"));

        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);

        Assert.Equal(zip, GameArgument(zip));
        Assert.False(Directory.Exists(DosGames.UnpackedRoot(zip, _paths.Roms) + ".partial"));

        // Remembered, so the next start doesn't unpack it again: a folder left where it would unpack shows whether it tried.
        Directory.CreateDirectory(DosGames.UnpackedRoot(zip, _paths.Roms) + ".partial");
        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);
        Assert.True(Directory.Exists(DosGames.UnpackedRoot(zip, _paths.Roms) + ".partial"));
        Assert.Equal(zip, GameArgument(zip));
    }

    [Theory]
    [InlineData("Mount C \".\\\"", true)]        // Dungeon Keeper
    [InlineData("@mount c .\\", true)]
    [InlineData("mount C \"..\"", true)]         // GOG setups started from a DOSBOX folder inside the game's
    [InlineData("mount C \"C:\\GOG Games\\Dungeon Keeper\"", false)]
    [InlineData("mount D \".\\\"", false)]
    public void Only_a_setup_that_mounts_its_own_folder_as_C_is_GOG_s(string line, bool mounts) =>
        Assert.Equal(mounts, DosGames.MountsItsFolderAsC("[autoexec]\r\n" + line + "\r\n"));

    [Fact]
    public async Task A_DOS_game_in_another_core_is_given_its_ZIP()
    {
        string zip = Zip(("Dungeon Keeper/KEEPER.EXE", "exe"), ("Dungeon Keeper/KEEPER.conf", GogConf));
        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);

        Assert.Equal(zip, DosGames.Resolve("dos", "dosbox_core_libretro", zip, _paths.Roms));
        Assert.NotEqual(zip, DosGames.Resolve("dos", "dosbox_pure_libretro", zip, _paths.Roms));
    }

    [Fact]
    public async Task A_game_unpacked_earlier_is_not_unpacked_again_and_a_new_download_is()
    {
        string zip = Zip(("Dungeon Keeper/KEEPER.EXE", "exe"), ("Dungeon Keeper/KEEPER.conf", GogConf));
        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);
        string folder = GameArgument(zip);
        File.WriteAllText(Path.Combine(folder, "KEEPER.EXE"), "changed by the game");

        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);
        Assert.Equal("changed by the game", File.ReadAllText(Path.Combine(GameArgument(zip), "KEEPER.EXE")));

        File.Delete(zip);
        Zip(("Dungeon Keeper/KEEPER.EXE", "new version"), ("Dungeon Keeper/KEEPER.conf", GogConf));
        File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddMinutes(1));   // the server's copy changed and was downloaded again
        Assert.Equal(zip, GameArgument(zip));   // never the old folder for a new ZIP
        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);
        Assert.Equal("new version", File.ReadAllText(Path.Combine(GameArgument(zip), "KEEPER.EXE")));
    }

    /// <summary>
    /// ZIPs that DOSBox Pure is given as they are: the folder is only made C: when GOG's own setup says to. In order: the game's files at
    /// the top; one folder but no DOSBox setup; a setup that mounts another folder; a setup deeper in the folder; two folders; names written
    /// with "\", which would unpack as flat files on Linux.
    /// </summary>
    public static TheoryData<string[]> ZipsLeftAsTheyAre => new()
    {
        { ["KEEPER.EXE", "KEEPER.conf"] },
        { ["Dungeon Keeper/KEEPER.EXE"] },
        { ["Dungeon Keeper/KEEPER.EXE", "Dungeon Keeper/other.conf"] },
        { ["Dungeon Keeper/KEEPER.EXE", "Dungeon Keeper/DOSBOX/KEEPER.conf"] },
        { ["Dungeon Keeper/KEEPER.EXE", "Dungeon Keeper/KEEPER.conf", "Extras/manual.txt"] },
        { ["Dungeon Keeper\\KEEPER.EXE", "Dungeon Keeper\\KEEPER.conf"] },
    };

    [Theory]
    [MemberData(nameof(ZipsLeftAsTheyAre))]
    public async Task Other_ZIPs_are_started_as_they_are(string[] names)
    {
        string zip = Zip(names.Select(n => (n, n.EndsWith("other.conf", StringComparison.Ordinal) ? "[autoexec]\r\nmount C \"C:\\GOG Games\\Dungeon Keeper\"\r\n" : n.EndsWith(".conf", StringComparison.Ordinal) ? GogConf : "x")).ToArray());

        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);

        Assert.True(File.Exists(zip));
        Assert.Equal(zip, GameArgument(zip));
    }

    [Theory]
    [InlineData("dos")]       // on when the core asks for the keyboard, which DOSBox Pure does
    [InlineData("odyssey")]   // the Odyssey's player 2 plays on keys RetroArch keeps (O, P, K, L)
    public void RetroArch_hands_DOSBox_Pure_the_whole_keyboard_and_leaves_the_players_own_setting_alone(string platform)
    {
        string install = _manager.InstallDir(EmulatorCatalog.RetroArch);
        string global = Path.Combine(install, "retroarch.cfg");
        File.WriteAllText(global, "input_auto_game_focus = \"1\"\n");   // what the player chose in RetroArch for every core
        string overrideFile = DosGames.OverrideFile(install);
        Directory.CreateDirectory(Path.GetDirectoryName(overrideFile)!);
        File.WriteAllText(overrideFile, "video_smooth = \"true\"\n");   // a DOSBox Pure override of the player's own

        EmulatorCatalog.RetroArch.Configure!(Context(platform, "dosbox_pure_libretro"));
        EmulatorCatalog.RetroArch.Configure!(Context("snes", "snes9x_libretro"));

        string over = File.ReadAllText(overrideFile);
        Assert.Contains("input_auto_game_focus = \"2\"", over);
        Assert.Contains("video_smooth = \"true\"", over);
        string cfg = File.ReadAllText(global);
        Assert.Contains("input_auto_game_focus = \"1\"", cfg);   // every other core keeps it
        Assert.Contains($"rgui_config_directory = \"{Path.Combine(install, "config")}\"", cfg);   // where RetroArch looks for the override
        Assert.Contains("auto_overrides_enable = \"true\"", cfg);   // and that it reads overrides at all
    }

    [Fact]
    public void Another_core_leaves_DOSBox_Pures_override_unwritten_and_the_first_DOS_game_makes_it()
    {
        string overrideFile = DosGames.OverrideFile(_manager.InstallDir(EmulatorCatalog.RetroArch));
        EmulatorCatalog.RetroArch.Configure!(Context("snes", "snes9x_libretro"));
        Assert.False(File.Exists(overrideFile));

        EmulatorCatalog.RetroArch.Configure!(Context("dos", "dosbox_pure_libretro"));   // no "config" folder yet
        Assert.Contains("input_auto_game_focus = \"2\"", File.ReadAllText(overrideFile));
    }

    /// <summary>A RetroArch launch of a stand-in game for this platform and core.</summary>
    private LaunchContext Context(string platform, string core) =>
        _manager.BuildContext(new EmulatorRequirement(EmulatorCatalog.RetroArch, platform, core, true), _exe, Path.Combine(_root, "game.zip"), [], 314);

    [Theory]
    [InlineData("Dungeon Keeper.zip", true)]
    [InlineData("content/Games/DOS/Dungeon Keeper.zip", true)]   // deep in a folder download
    [InlineData("", false)]                                        // the game folder itself
    [InlineData("..", false)]                                      // the platform's folder
    [InlineData("../../../elsewhere/dos/314/Dungeon Keeper.zip", false)]   // outside the cache
    public void The_cache_says_which_game_folder_a_file_is_in(string inGame, bool found)
    {
        // The game folder as the cache itself makes it, so a change to its layout fails here.
        string gameDir = new CacheService(_paths, () => null).RomDirectory(new RommRom { Id = 314, PlatformSlug = "dos" });
        string path = Path.GetFullPath(Path.Combine(gameDir, inGame.Replace('/', Path.DirectorySeparatorChar)));
        Assert.Equal(found ? gameDir : null, CacheService.RomDirectoryOf(path, _paths.Roms));
    }

    [Fact]
    public async Task A_GOG_ZIP_handed_over_in_short_8_3_form_is_still_unpacked_outside_content()
    {
        // An accented folder inside a folder download: AsciiLaunchPath hands RetroArch the short form of the whole path, in which plain-letter
        // folders such as "Dungeon Keeper" are shortened too.
        string zip = Zip(("Dungeon Keeper/KEEPER.EXE", "exe"), ("Dungeon Keeper/KEEPER.conf", GogConf), ("Dungeon Keeper/CD/GAME.CUE", "x"));
        string romDir = Path.GetDirectoryName(zip)!;
        string accented = Path.Combine(romDir, "content", "Jeux démo long name", "Dungeon Keeper.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(accented)!);
        File.Move(zip, accented);
        // Linux, or a drive that keeps no 8.3 names: nothing to try, and the test passes without checking anything (xUnit 2 can't skip at run
        // time without another package). Windows drives, CI's included, keep them by default.
        if (AsciiLaunchPath.ShortPathOf(accented) is not { } shortZip) return;

        Assert.Equal(Path.Combine(romDir, "unpacked"), DosGames.UnpackedRoot(shortZip, _paths.Roms));
        await _manager.PrepareRomAsync(Dos(), accented, [], null, default, 314);
        Assert.True(Directory.Exists(Path.Combine(romDir, "unpacked")));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(accented)!, "unpacked")));
    }
}
