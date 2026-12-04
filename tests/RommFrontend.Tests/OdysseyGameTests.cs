using System.Text;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for Magnavox Odyssey games, played by Odyemu inside DOSBox Pure.</summary>
public sealed class OdysseyGameTests : IDisposable
{
    private const string Tennis = "2-4\r\n6-8-10-20-22\r\n30-34\r\n31-39\r\n35-37\r\n42-44\r\n@TENNIS.BO1\r\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-odyssey-" + Guid.NewGuid().ToString("N"));

    public OdysseyGameTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Write(string relative, string text)
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>The game as RomM sends a folder game: its files and the playlist RomM adds, which is what the app picks to launch.</summary>
    private string TennisFolder(bool withOverlay = true)
    {
        Write("game/content/TENNIS.MO1", Tennis);
        if (withOverlay) Write("game/content/TENNIS.BO1", "overlay");
        return Write("game/content/TENNIS.m3u", "TENNIS.BO1\r\nTENNIS.MO1");
    }

    private LaunchContext Context(string romPath, string platform = "odyssey", string core = "dosbox_pure_libretro")
    {
        string install = Path.Combine(_root, "retroarch");
        return new LaunchContext
        {
            RomPath = romPath, InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"), PlatformSlug = platform,
            CorePath = Path.Combine(install, "cores", core + ".dll"), BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")), RomId = 311,
        };
    }

    /// <summary>Stands in for Odyemu's program files, so no test reaches the internet.</summary>
    private void FakeOdyemu(LaunchContext ctx)
    {
        string dir = OdysseyGame.OdyemuDir(ctx);
        Directory.CreateDirectory(dir);
        foreach (string name in OdysseyGame.ProgramFiles) File.WriteAllText(Path.Combine(dir, name), name);
    }

    [Fact]
    public void Only_an_Odyssey_game_in_DOSBox_Pure_is_set_up_for_Odyemu()
    {
        string rom = TennisFolder();
        Assert.True(OdysseyGame.Applies(Context(rom)));
        Assert.False(OdysseyGame.Applies(Context(rom, platform: "dos")));
        Assert.False(OdysseyGame.Applies(Context(rom, core: "o2em_libretro")));
        Assert.Equal(["dosbox_pure_libretro"], PlatformCatalog.RetroArchCoreOptions["odyssey"]);
    }

    [Fact]
    public void The_cartridge_is_found_beside_the_playlist_RomM_adds_to_a_folder_game()
    {
        string rom = TennisFolder();
        Assert.Equal(Path.Combine(_root, "game", "content", "TENNIS.MO1"), OdysseyGame.FindCartridge(rom));
        Assert.Equal(Path.Combine(_root, "game", "content", "TENNIS.MO1"), OdysseyGame.FindCartridge(Path.Combine(_root, "game", "content", "TENNIS.MO1")));
        Assert.Null(OdysseyGame.FindCartridge(Write("other/readme.txt", "no cartridge here")));
    }

    [Fact]
    public async Task The_game_starts_from_a_folder_of_Odyemu_the_cartridge_its_overlay_and_the_start_files()
    {
        LaunchContext ctx = Context(TennisFolder());
        FakeOdyemu(ctx);
        await OdysseyGame.PrepareAsync(ctx, null, default);

        string run = OdysseyGame.RunFolder(ctx);
        Assert.Equal("TENNIS", Path.GetFileName(run));   // RetroArch names the game's saves and states after it, as it does the game file
        Assert.Equal(
            new[] { "DOS.YML", "DOSBOX.BAT", "GAME.MO1", "KEYBOARD.DAT", "ODYEMU.EXE", "ODYEMU.INI", "TENNIS.BO1" },
            Directory.EnumerateFiles(run).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(Tennis, File.ReadAllText(Path.Combine(run, "GAME.MO1")));
        Assert.Equal("ODYEMU GAME.MO1\r\n", File.ReadAllText(Path.Combine(run, "DOSBOX.BAT")));
        string mapping = File.ReadAllText(Path.Combine(run, "DOS.YML"));
        Assert.Contains("input_pad_b: z", mapping);   // the bottom face button serves
        Assert.Contains("input_pad_l: t", mapping);

        Assert.Contains(Q(run), EmulatorCatalog.RetroArch.BuildArguments(ctx));
    }

    private static string Q(string path) => "\"" + path + "\"";

    [Fact]
    public async Task A_cartridge_whose_overlay_is_missing_is_not_started_and_the_overlay_is_named()
    {
        LaunchContext ctx = Context(TennisFolder(withOverlay: false));
        InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => OdysseyGame.PrepareAsync(ctx, null, default));
        Assert.Equal("TENNIS.MO1 needs the overlay TENNIS.BO1, which isn't with the game. Add it to the game's folder in RomM.", ex.Message);
    }

    [Fact]
    public async Task An_overlay_named_with_a_folder_is_never_read()
    {
        Write("secret.bo1", "not the game's");
        Write("game/content/BAD.MO1", "2-4\r\n@..\\..\\secret.bo1\r\n");
        LaunchContext ctx = Context(Path.Combine(_root, "game", "content", "BAD.MO1"));
        FakeOdyemu(ctx);
        await Assert.ThrowsAsync<InvalidDataException>(() => OdysseyGame.PrepareAsync(ctx, null, default));
        Assert.Null(OdysseyGame.Beside(Path.Combine(_root, "game", "content", "BAD.MO1"), "../../secret.bo1"));
    }

    [Fact]
    public void Odyemu_is_refused_unless_it_is_the_known_download()
    {
        string dir = Path.Combine(_root, "odyemu");
        Assert.Throws<InvalidDataException>(() => OdysseyGame.InstallOdyemu(Encoding.ASCII.GetBytes("not odyemu"), dir));
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void The_run_folder_is_never_the_folder_above_it()
    {
        foreach (string name in new[] { "...m3u", ".m3u", " .m3u" })
            Assert.Equal("game", Path.GetFileName(OdysseyGame.RunFolder(Context(Path.Combine(_root, name)))));
    }
}
