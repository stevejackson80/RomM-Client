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

    private static string Q(string path) => "\"" + path + "\"";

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
        string install = Path.Combine(_root, "RomM.Client", "retroarch");   // a dot in the path, as under ~/.local on Linux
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
    public async Task The_game_starts_from_a_batch_file_beside_Odyemu_the_cartridge_and_its_overlay()
    {
        LaunchContext ctx = Context(TennisFolder());
        FakeOdyemu(ctx);
        await OdysseyGame.PrepareAsync(ctx, null, default);

        string run = OdysseyGame.RunFolder(ctx);
        Assert.Equal(
            new[] { "DOS.YML", "GAME.MO1", "KEYBOARD.DAT", "ODYEMU.EXE", "ODYEMU.INI", "ODYSSEY.BAT", "TENNIS.BO1" },
            Directory.EnumerateFiles(run).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(Tennis, File.ReadAllText(Path.Combine(run, "GAME.MO1")));
        Assert.Equal("@ODYEMU GAME.MO1\r\n", File.ReadAllText(Path.Combine(run, "ODYSSEY.BAT")));
        string mapping = File.ReadAllText(Path.Combine(run, "DOS.YML"));
        Assert.Contains("input_pad_b: z", mapping);   // the bottom face button serves
        Assert.Contains("input_pad_l: t", mapping);

        // RetroArch is given the batch file, not the folder, so its saves are named "ODYSSEY" even with a dot in the path; the app looks for them there.
        Assert.Contains(Q(OdysseyGame.StartFile(ctx)), EmulatorCatalog.RetroArch.BuildArguments(ctx));
        Assert.All(EmulatorCatalog.RetroArchSaves(ctx), s => Assert.StartsWith("ODYSSEY.", Path.GetFileName(s.LocalPath)));
    }

    [Fact]
    public async Task A_start_menu_set_to_always_show_for_DOS_does_not_stop_an_Odyssey_game()
    {
        LaunchContext ctx = Context(TennisFolder());
        FakeOdyemu(ctx);
        string options = OdysseyGame.OptionsFile(ctx);
        Assert.Equal(Path.Combine(ctx.InstallDir, "config", "DOSBox-pure", "ODYSSEY.opt"), options);
        Directory.CreateDirectory(Path.GetDirectoryName(options)!);
        File.WriteAllLines(options, ["dosbox_pure_menu_time = \"-1\"", "dosbox_pure_cycles = \"max\""]);

        await OdysseyGame.PrepareAsync(ctx, null, default);
        string[] lines = File.ReadAllLines(options);
        Assert.Contains("dosbox_pure_menu_time = \"99\"", lines);
        Assert.Contains("dosbox_pure_cycles = \"max\"", lines);   // a choice made during an Odyssey game is kept
        Assert.False(File.Exists(Path.Combine(ctx.InstallDir, "config", "DOSBox-pure", "DOSBox-pure.opt")));   // DOS games' options are left alone
    }

    [WindowsFact]   // only Windows refuses to delete an open file
    public async Task A_game_still_open_in_RetroArch_is_reported_plainly()
    {
        LaunchContext ctx = Context(TennisFolder());
        FakeOdyemu(ctx);
        await OdysseyGame.PrepareAsync(ctx, null, default);
        using (FileStream held = new(Path.Combine(OdysseyGame.RunFolder(ctx), "GAME.MO1"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OdysseyGame.PrepareAsync(ctx, null, default));
            Assert.Equal("The last Odyssey game is still open in RetroArch. Close RetroArch and try again.", ex.Message);
        }
    }

    [Theory]
    [InlineData("ODYEMU.EXE")]
    [InlineData("ODYEMU.INI")]
    [InlineData("KEYBOARD.DAT")]
    [InlineData("GAME.MO1")]
    [InlineData("ODYSSEY.BAT")]
    [InlineData("DOS.YML")]
    [InlineData("AUTOBOOT.DBP")]   // DOSBox Pure would start what this names instead of ODYSSEY.BAT
    [InlineData("DOSBOX.BAT")]
    public async Task Only_an_overlay_is_taken_from_beside_the_cartridge(string own)
    {
        Write("game/content/" + own, "from the server");
        Write("game/content/BAD.MO1", $"2-4\r\n@{own}\r\n");
        LaunchContext ctx = Context(Path.Combine(_root, "game", "content", "BAD.MO1"));
        FakeOdyemu(ctx);
        await Assert.ThrowsAsync<InvalidDataException>(() => OdysseyGame.PrepareAsync(ctx, null, default));
        Assert.Null(OdysseyGame.Beside(Path.Combine(_root, "game", "content", "BAD.MO1"), own.ToLowerInvariant()));
    }

    [WindowsFact]   // only Windows shortens a core path under an accented folder to its 8.3 name
    public void An_install_under_an_accented_folder_is_still_known_as_DOSBox_Pure()
    {
        AppPaths paths = new(Path.Combine(_root, "José"));
        paths.EnsureCreated();
        EmulatorManager manager = new(paths, new AppSettings(), EmulatorHost.Windows);
        string install = manager.InstallDir(EmulatorCatalog.RetroArch);
        string exe = Path.Combine(install, "retroarch.exe");
        Directory.CreateDirectory(Path.Combine(install, "cores"));
        File.WriteAllText(exe, "exe");
        File.WriteAllText(Path.Combine(install, "cores", "dosbox_pure_libretro.dll"), "core");
        EmulatorRequirement req = new(EmulatorCatalog.RetroArch, "odyssey", "dosbox_pure_libretro", true);

        LaunchContext ctx = manager.BuildContext(req, exe, TennisFolder(), [], 311);
        Assert.True(OdysseyGame.Applies(ctx), ctx.CorePath);
    }

    [Fact]
    public async Task An_emulators_prepare_step_runs_only_for_the_platforms_it_is_for()
    {
        AppPaths paths = new(Path.Combine(_root, "data"));
        paths.EnsureCreated();
        EmulatorManager manager = new(paths, new AppSettings(), EmulatorHost.Windows);
        List<string> prepared = [];
        EmulatorDefinition emulator = new()
        {
            Id = "fake", Name = "Fake", Source = EmulatorCatalog.RetroArch.Source, ExeName = "fake.exe", Platforms = ["snes", "odyssey"],
            BuildArguments = _ => "",
            PrepareRom = (ctx, _, _) => { prepared.Add(ctx.PlatformSlug); return Task.CompletedTask; },
            PrepareRomPlatforms = ["odyssey"],
        };
        string install = manager.InstallDir(emulator);
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "fake.exe"), "exe");

        await manager.PrepareRomAsync(new EmulatorRequirement(emulator, "snes", null, true), Write("snes/game.sfc", "rom"), [], null, default);
        await manager.PrepareRomAsync(new EmulatorRequirement(emulator, "odyssey", null, true), TennisFolder(), [], null, default);
        Assert.Equal(["odyssey"], prepared);
        Assert.Equal(["odyssey", "dos"], EmulatorCatalog.RetroArch.PrepareRomPlatforms);   // RetroArch prepares Odyssey and DOS games only
    }

    [Fact]
    public void A_folder_that_cannot_be_made_says_so_in_plain_words()
    {
        LaunchContext ctx = Context(TennisFolder());
        FakeOdyemu(ctx);
        File.Delete(Path.Combine(OdysseyGame.OdyemuDir(ctx), "ODYEMU.INI"));   // a copy that fails part way
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() =>
            OdysseyGame.BuildRunFolder(OdysseyGame.OdyemuDir(ctx), Path.Combine(_root, "game", "content", "TENNIS.MO1"), OdysseyGame.RunFolder(ctx)));
        Assert.StartsWith("The Odyssey game couldn't be set up in ", ex.Message);
    }

    [WindowsFact]   // only Windows RetroArch cannot read other letters on its command line
    public async Task RetroArch_is_given_a_plain_letters_path_to_the_start_file_under_an_accented_folder()
    {
        LaunchContext plain = Context(TennisFolder());
        string install = Path.Combine(_root, "José", "retroarch");
        LaunchContext ctx = new()
        {
            RomPath = plain.RomPath, InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"), PlatformSlug = "odyssey",
            CorePath = Path.Combine(install, "cores", "dosbox_pure_libretro.dll"), BiosFiles = [], Paths = plain.Paths, RomId = 311,
        };
        FakeOdyemu(ctx);
        await OdysseyGame.PrepareAsync(ctx, null, default);
        string args;
        try { args = EmulatorCatalog.RetroArch.BuildArguments(ctx); }
        catch (InvalidOperationException ex)
        {
            // A drive with 8.3 names turned off gives the folder no plain-letter name: then the player is told plainly, which is all that can be done.
            Assert.Contains("Move the app's data folder to a path with plain letters only.", ex.Message);
            return;
        }
        string game = args[(args.TrimEnd('"').LastIndexOf('"') + 1)..].TrimEnd('"');   // the last argument: the game
        Assert.True(AsciiLaunchPath.IsAscii(game), game);
        Assert.True(File.Exists(game));
        Assert.Equal("@ODYEMU GAME.MO1\r\n", File.ReadAllText(game));
    }

    [Fact]
    public async Task A_cartridge_far_too_big_to_be_one_is_not_read()
    {
        LaunchContext ctx = Context(Write("game/content/HUGE.MO1", new string('2', (int)OdysseyGame.MaxCartridgeBytes + 1)));
        InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => OdysseyGame.PrepareAsync(ctx, null, default));
        Assert.Equal("HUGE.MO1 is too big to be an Odyssey cartridge. Check the game's files in RomM.", ex.Message);
    }

    [Fact]
    public async Task A_zipped_game_is_asked_for_unzipped()
    {
        LaunchContext ctx = Context(Write("game/Tennis.zip", "zip"));
        InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => OdysseyGame.PrepareAsync(ctx, null, default));
        Assert.Equal("Tennis.zip is zipped. Store the game's .MO1 file, and its .BO1 overlay if it has one, unzipped in its folder in RomM.", ex.Message);
    }

    [Fact]
    public async Task RetroArchs_prepare_step_leaves_other_platforms_alone()
    {
        string path = Write("snes/game.sfc", "rom");
        LaunchContext ctx = Context(path, platform: "snes", core: "snes9x_libretro");
        await EmulatorCatalog.RetroArch.PrepareRom!(ctx, null, default);
        Assert.False(Directory.Exists(OdysseyGame.OdyemuDir(ctx)));   // nothing was fetched or built
        Assert.Contains(Q(path), EmulatorCatalog.RetroArch.BuildArguments(ctx));
    }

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

    /// <summary>A download that fails the way the network can: the connection drops, or the request times out.</summary>
    private sealed class FailingHandler(Exception failure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromException<HttpResponseMessage>(failure);
    }

    [Fact]
    public async Task A_download_that_fails_or_times_out_says_so_in_plain_words()
    {
        foreach (Exception failure in new Exception[] { new HttpRequestException("refused"), new IOException("reset"), new TaskCanceledException("timeout") })
        {
            using (HttpClient http = new(new FailingHandler(failure)))
            {
                InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OdysseyGame.DownloadOdyemuAsync(http, Path.Combine(_root, "odyemu"), default));
                Assert.Equal("Odyemu, which plays Odyssey games, didn't download from pong-story.com. Check the internet connection and try again.", ex.Message);
            }
        }
    }

    /// <summary>A server that answers every request with the same status and no body.</summary>
    private sealed class StatusHandler(System.Net.HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(status));
    }

    [Fact]
    public async Task A_download_the_site_no_longer_has_asks_for_a_report_not_a_better_connection()
    {
        using (HttpClient http = new(new StatusHandler(System.Net.HttpStatusCode.NotFound)))
        {
            InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => OdysseyGame.DownloadOdyemuAsync(http, Path.Combine(_root, "odyemu"), default));
            Assert.Equal("pong-story.com didn't send Odyemu (it answered 404), so Odyssey games can't start. Send a report from Report a problem on the main menu so the app can be updated.", ex.Message);
        }
    }

    [Fact]
    public async Task The_player_cancelling_the_download_is_still_a_cancel()
    {
        using (CancellationTokenSource cancelled = new())
        {
            cancelled.Cancel();
            using (HttpClient http = new(new FailingHandler(new TaskCanceledException())))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OdysseyGame.DownloadOdyemuAsync(http, Path.Combine(_root, "odyemu"), cancelled.Token));
            }
        }
    }
}
