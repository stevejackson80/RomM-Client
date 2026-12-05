using System.IO.Compression;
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
    private readonly EmulatorManager _manager;
    private readonly string _exe;

    public DosGameTests()
    {
        AppPaths paths = new(Path.Combine(_root, "data"));
        paths.EnsureCreated();
        _manager = new(paths, new AppSettings(), EmulatorHost.Windows);
        string install = _manager.InstallDir(EmulatorCatalog.RetroArch);
        _exe = Path.Combine(install, "retroarch.exe");
        Directory.CreateDirectory(Path.Combine(install, "cores"));
        File.WriteAllText(_exe, "exe");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    private static EmulatorRequirement Dos() => new(EmulatorCatalog.RetroArch, "dos", "dosbox_pure_libretro", true);

    /// <summary>Makes a downloaded game's ZIP, where the cache keeps it, from (path in the ZIP, text) pairs.</summary>
    private string Zip(params (string Name, string Text)[] files)
    {
        string dir = Path.Combine(_root, "cache", "roms", "dos", "314");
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
        Assert.Equal("Dungeon Keeper", Path.GetFileName(folder));   // what saves and states are named after, as for the ZIP
        Assert.Equal("exe", File.ReadAllText(Path.Combine(folder, "KEEPER.EXE")));   // at the top, so it is C:\KEEPER.EXE as GOG has it
        Assert.True(File.Exists(Path.Combine(folder, "CD", "GAME.INS")));   // DOSBox Pure finds the CD image in the folder, as in a ZIP
        Assert.True(File.Exists(Path.Combine(folder, "DATA", "MAIN.DAT")));
        Assert.Equal("Dungeon Keeper.state.auto", Path.GetFileName(_manager.SaveItemsFor(Dos(), zip, 314)[1].LocalPath));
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

    /// <summary>ZIPs that DOSBox Pure is given as they are: the folder is only made C: when GOG's own setup says to.</summary>
    public static TheoryData<string, string[]> ZipsLeftAsTheyAre => new()
    {
        { "the game's files at the top", ["KEEPER.EXE", "KEEPER.conf"] },
        { "one folder but no DOSBox setup", ["Dungeon Keeper/KEEPER.EXE"] },
        { "a setup that mounts another folder", ["Dungeon Keeper/KEEPER.EXE", "Dungeon Keeper/other.conf"] },
        { "a setup deeper in the folder", ["Dungeon Keeper/KEEPER.EXE", "Dungeon Keeper/DOSBOX/KEEPER.conf"] },
        { "two folders", ["Dungeon Keeper/KEEPER.EXE", "Dungeon Keeper/KEEPER.conf", "Extras/manual.txt"] },
    };

    [Theory]
    [MemberData(nameof(ZipsLeftAsTheyAre))]
    public async Task Other_ZIPs_are_started_as_they_are(string layout, string[] names)
    {
        Assert.NotEmpty(layout);
        string zip = Zip(names.Select(n => (n, n.EndsWith("other.conf") ? "[autoexec]\r\nmount C \"C:\\GOG Games\\Dungeon Keeper\"\r\n" : n.EndsWith(".conf") ? GogConf : "x")).ToArray());

        await _manager.PrepareRomAsync(Dos(), zip, [], null, default, 314);

        Assert.True(File.Exists(zip));
        Assert.Equal(zip, GameArgument(zip));
    }

    [Theory]
    [InlineData("dos", "dosbox_pure_libretro", "2")]       // on when the core asks for the keyboard, which DOSBox Pure does
    [InlineData("odyssey", "dosbox_pure_libretro", "2")]   // the Odyssey's player 2 plays on keys RetroArch keeps (O, P, K, L)
    [InlineData("snes", "snes9x_libretro", "0")]           // every other core keeps RetroArch's keyboard hotkeys
    public void RetroArch_hands_DOSBox_Pure_the_whole_keyboard(string platform, string core, string focus)
    {
        LaunchContext ctx = _manager.BuildContext(new EmulatorRequirement(EmulatorCatalog.RetroArch, platform, core, true), _exe, Path.Combine(_root, "game.zip"), [], 314);
        EmulatorCatalog.RetroArch.Configure!(ctx);
        Assert.Contains($"input_auto_game_focus = \"{focus}\"", File.ReadAllText(Path.Combine(ctx.InstallDir, "retroarch.cfg")));
    }
}
