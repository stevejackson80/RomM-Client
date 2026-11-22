using System.IO.Compression;
using System.Runtime.InteropServices;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for RPCS3.</summary>
public sealed class Rpcs3Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-rpcs3-" + Guid.NewGuid().ToString("N"));

    public Rpcs3Tests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string[]? bios = null, string? exe = null, EmulatorHost? host = null, string? rom = null, GamepadInfo? pad = null, int romId = 0)
    {
        string install = Path.Combine(_root, "rpcs3");
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = rom ?? Path.Combine(_root, "game.iso"), InstallDir = install, ExePath = exe ?? Path.Combine(install, "rpcs3.exe"),
            PlatformSlug = "ps3", BiosFiles = bios ?? [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows,
            Gamepad = pad, RomId = romId,
        };
    }

    // ------------------------------------------------------------------ YamlSettings

    [Fact]
    public void Yaml_settings_change_one_value_and_leave_everything_else_as_it_was()
    {
        string path = Path.Combine(_root, "config.yml");
        File.WriteAllText(path, "Core:\n  Preferred SPU Threads: 0\n  Debug: true\nMiscellaneous:\n  Exit RPCS3 when process finishes: false\n  Show trophy popups: true\nLog:\n  {}\n");

        YamlSettings yaml = new(path);
        Assert.Equal("false", yaml.Get("Miscellaneous", "Exit RPCS3 when process finishes"));
        yaml.Set("Miscellaneous", "Exit RPCS3 when process finishes", "true");
        yaml.Save();

        string[] lines = File.ReadAllLines(path);
        Assert.Equal(
            ["Core:", "  Preferred SPU Threads: 0", "  Debug: true", "Miscellaneous:", "  Exit RPCS3 when process finishes: true", "  Show trophy popups: true", "Log:", "  {}"],
            lines);
    }

    [Fact]
    public void Yaml_settings_add_a_missing_key_to_its_section_and_a_missing_section_at_the_end()
    {
        string path = Path.Combine(_root, "config.yml");
        File.WriteAllText(path, "Miscellaneous:\n  Show trophy popups: true\n\nLog:\n  {}\n");

        YamlSettings yaml = new(path);
        yaml.Set("Miscellaneous", "Start games in fullscreen mode", "true");   // a new key: goes with its own section
        yaml.Set("Video", "Renderer", "Vulkan");                               // a new section
        yaml.Save();

        string text = File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.Contains("Miscellaneous:\n  Show trophy popups: true\n  Start games in fullscreen mode: true\n", text);
        Assert.EndsWith("Video:\n  Renderer: Vulkan\n", text);
        Assert.Equal("Vulkan", new YamlSettings(path).Get("Video", "Renderer"));
    }

    [Fact]
    public void Yaml_settings_do_not_mistake_a_deeper_key_or_another_section_for_the_one_asked_about()
    {
        string path = Path.Combine(_root, "config.yml");
        File.WriteAllText(path, "Video:\n  Vulkan:\n    Renderer: nested\n  Renderer: Vulkan\nAudio:\n  Renderer: Cubeb\n");
        YamlSettings yaml = new(path);
        Assert.Equal("Vulkan", yaml.Get("Video", "Renderer"));
        Assert.Equal("Cubeb", yaml.Get("Audio", "Renderer"));
        Assert.Null(yaml.Get("Video", "Missing"));
        Assert.Null(yaml.Get("Nope", "Renderer"));
    }

    [Fact]
    public void Yaml_settings_start_a_file_that_does_not_exist()
    {
        string path = Path.Combine(_root, "sub", "config.yml");
        YamlSettings yaml = new(path);
        yaml.Set("Miscellaneous", "A", "1");
        yaml.Save();
        Assert.Equal("1", new YamlSettings(path).Get("Miscellaneous", "A"));
    }

    // ------------------------------------------------------------------ setup

    [Fact]
    public void Games_start_fullscreen_through_the_command_line_and_rpcs3_exits_when_the_game_ends()
    {
        EmulatorDefinition rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        Assert.Equal($"--no-gui --fullscreen \"{Path.Combine(_root, "game.iso")}\"", rpcs3.BuildArguments(Context()));

        LaunchContext ctx = Context();
        rpcs3.Configure!(ctx);
        YamlSettings yaml = new(Path.Combine(ctx.InstallDir, "config", "config.yml"));
        Assert.Equal("true", yaml.Get("Miscellaneous", "Exit RPCS3 when process finishes"));
        Assert.Equal("true", yaml.Get("Miscellaneous", "Start games in fullscreen mode"));
    }

    [Fact]
    public void The_exit_question_and_the_other_boxes_a_controller_cannot_answer_are_switched_off()
    {
        LaunchContext ctx = Context();
        string file = Rpcs3Setup.GuiSettingsFile(ctx);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, ["[Meta]", "attachCommandLine=false", "", "[main_window]", "geometry=abc", "confirmationBoxExitGame=true"]);

        EmulatorCatalog.ById("rpcs3")!.Configure!(ctx);

        IniFile ini = new(file);
        Assert.Equal("false", ini.Get("main_window", "confirmationBoxExitGame"));   // RPCS3's own "Don't show again" for exiting
        Assert.Equal("false", ini.Get("main_window", "confirmationBoxBootGame"));
        Assert.Equal("false", ini.Get("main_window", "infoBoxEnabledWelcome"));
        Assert.Equal("abc", ini.Get("main_window", "geometry"));                    // RPCS3's other settings are left as they were
        Assert.Equal("false", ini.Get("Meta", "attachCommandLine"));
        Assert.Equal(Path.Combine(ctx.InstallDir, "GuiConfigs", "CurrentSettings.ini"), file);
        Assert.Equal(file, Rpcs3Setup.GuiSettingsFile(Context(host: EmulatorHost.Linux)));   // the same place on Linux
    }

    [Fact]
    public void On_linux_the_settings_go_where_rpcs3_reads_them_which_is_not_where_windows_keeps_them()
    {
        LaunchContext linux = Context(host: EmulatorHost.Linux);
        EmulatorCatalog.ById("rpcs3")!.Configure!(linux);
        Assert.Equal(Path.Combine(linux.InstallDir, "config.yml"), Rpcs3Setup.ConfigFile(linux));
        Assert.Equal("true", new YamlSettings(Path.Combine(linux.InstallDir, "config.yml")).Get("Miscellaneous", "Exit RPCS3 when process finishes"));
        Assert.False(File.Exists(Path.Combine(linux.InstallDir, "config", "config.yml")));
        Assert.EndsWith(Path.Combine("config", "config.yml"), Rpcs3Setup.ConfigFile(Context(host: EmulatorHost.Windows)));
    }

    [Fact]
    public void Rpcs3_is_available_on_linux_as_an_unpacked_appimage_that_keeps_its_data_in_the_install()
    {
        EmulatorDefinition rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        Assert.Equal("rpcs3", EmulatorCatalog.ForPlatform("ps3", null, EmulatorHost.Linux)?.Id);
        Assert.Equal("AppRun", rpcs3.ExeNameFor(EmulatorHost.Linux));
        Assert.Contains(rpcs3.Linux!.DataLinks!, l => l.Base == XdgBase.Config && l.Name == "rpcs3" && l.Target == "");
    }

    [Fact]
    public void Without_the_firmware_the_player_is_told_before_a_big_game_is_downloaded()
    {
        EmulatorDefinition rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        string install = Context().InstallDir;

        Assert.Equal(Rpcs3Setup.FirmwareMissing, rpcs3.CheckFirmware!([], install));
        Assert.Null(rpcs3.CheckFirmware!([Path.Combine(_root, "PS3UPDAT.PUP")], install));   // the server has it: it can be installed
        Assert.Null(rpcs3.CheckFirmware!([Path.Combine(_root, "ps3updat.pup")], install));   // whatever the case of its name

        InstallFirmwareFiles(install);                                                         // already installed earlier
        Assert.Null(rpcs3.CheckFirmware!([], install));
    }

    private static void InstallFirmwareFiles(string install)
    {
        string sys = Path.Combine(install, "dev_flash", "sys", "external");
        Directory.CreateDirectory(sys);
        File.WriteAllText(Path.Combine(sys, "liblv2.sprx"), "x");
    }

    [Fact]
    public void Firmware_that_rpcs3_has_unpacked_itself_counts_as_installed()
    {
        string install = Context().InstallDir;
        Assert.False(Rpcs3Setup.FirmwareInstalled(install));
        Directory.CreateDirectory(Path.Combine(install, "dev_flash", "sys"));
        Assert.False(Rpcs3Setup.FirmwareInstalled(install));   // an empty folder is not firmware
        File.WriteAllText(Path.Combine(install, "dev_flash", "sys", "internal.txt"), "x");
        Assert.True(Rpcs3Setup.FirmwareInstalled(install));

        // a leftover "installed" marker from an earlier version of the app proves nothing
        string other = Path.Combine(_root, "other-install");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, ".firmware-installed"), "");
        Assert.False(Rpcs3Setup.FirmwareInstalled(other));
    }

    [Fact]
    public async Task Starting_a_game_without_any_firmware_stops_with_a_clear_message()
    {
        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Rpcs3Setup.PrepareAsync(Context(), default));
        Assert.Equal(Rpcs3Setup.FirmwareMissing, ex.Message);
    }

    /// <summary>A stand-in for rpcs3 that records its arguments, can "install" firmware, and exits with the given code.</summary>
    private string FakeRpcs3(int exitCode, string argsFile, bool installsFirmware = false)
    {
        string install = Path.Combine(_root, "rpcs3");
        bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        string path = Path.Combine(_root, windows ? "fake-rpcs3.bat" : "fake-rpcs3.sh");
        if (windows)
        {
            string lines = "@echo off\r\necho %* > \"" + argsFile + "\"\r\n";
            if (installsFirmware) lines += $"mkdir \"{install}\\dev_flash\\sys\" 2>nul\r\necho x> \"{install}\\dev_flash\\sys\\lib.sprx\"\r\n";
            File.WriteAllText(path, lines + $"exit /b {exitCode}\r\n");
        }
        else
        {
            string lines = $"#!/bin/sh\necho \"$@\" > '{argsFile}'\n";
            if (installsFirmware) lines += $"mkdir -p '{install}/dev_flash/sys'\necho x > '{install}/dev_flash/sys/lib.sprx'\n";
            File.WriteAllText(path, lines + $"exit {exitCode}\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return path;
    }

    private string FakePup()
    {
        string pup = Path.Combine(_root, "PS3UPDAT.PUP");
        File.WriteAllText(pup, "fake");
        return pup;
    }

    [Fact]
    public async Task The_firmware_is_installed_once_with_no_windows_and_only_when_it_is_missing()
    {
        string argsFile = Path.Combine(_root, "args.txt");
        LaunchContext ctx = Context([FakePup()], FakeRpcs3(0, argsFile, installsFirmware: true));
        List<string> reports = new();

        await Rpcs3Setup.EnsureFirmwareAsync(ctx, new Progress<(string stage, double fraction)>(p => reports.Add(p.stage)), default);

        string args = File.ReadAllText(argsFile);
        Assert.Contains("--headless", args);               // no window, so nothing to click and nothing that blocks
        Assert.Contains("--installfw", args);
        Assert.Contains("PS3UPDAT.PUP", args);
        Assert.True(Rpcs3Setup.FirmwareInstalled(ctx.InstallDir));
        await Task.Delay(50);
        Assert.Contains("Installing the PlayStation 3 firmware", reports);

        File.Delete(argsFile);
        await Rpcs3Setup.EnsureFirmwareAsync(ctx, null, default);   // already there: nothing is run
        Assert.False(File.Exists(argsFile));
    }

    [Fact]
    public async Task An_install_that_leaves_no_firmware_behind_is_reported_even_when_rpcs3_says_it_exited_fine()
    {
        // headless RPCS3 exits with 0 whether or not the install worked
        LaunchContext ctx = Context([FakePup()], FakeRpcs3(0, Path.Combine(_root, "args.txt"), installsFirmware: false));
        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Rpcs3Setup.EnsureFirmwareAsync(ctx, null, default));
        Assert.Contains("could not install", ex.Message);
        Assert.False(Rpcs3Setup.FirmwareInstalled(ctx.InstallDir));   // so it is tried again next time
    }

    [Fact]
    public async Task An_install_that_worked_counts_even_if_rpcs3_crashes_while_closing()
    {
        // seen for real: a good install, then exit code -1073740791 as headless RPCS3 shut down
        LaunchContext ctx = Context([FakePup()], FakeRpcs3(3, Path.Combine(_root, "args.txt"), installsFirmware: true));
        await Rpcs3Setup.EnsureFirmwareAsync(ctx, null, default);
        Assert.True(Rpcs3Setup.FirmwareInstalled(ctx.InstallDir));
    }

    [Fact]
    public async Task Preparing_a_game_installs_the_firmware_first_so_it_happens_while_the_preparing_screen_is_showing()
    {
        string zip = MakeGameZip("Some Game.zip", "BLUS30443");
        LaunchContext ctx = Context([FakePup()], FakeRpcs3(0, Path.Combine(_root, "args.txt"), installsFirmware: true), rom: zip);
        List<string> stages = new();
        SyncProgress progress = new(stages);

        await EmulatorCatalog.ById("rpcs3")!.PrepareRom!(ctx, progress, default);

        Assert.True(Rpcs3Setup.FirmwareInstalled(ctx.InstallDir));
        Assert.True(Directory.Exists(Path.Combine(Path.GetDirectoryName(zip)!, "game")));
        Assert.Equal(["Installing the PlayStation 3 firmware", "Unpacking the PS3 game"], stages);
    }

    /// <summary>Progress that records at once (Progress&lt;T&gt; posts to another thread, which makes the order uncertain).</summary>
    private sealed class SyncProgress(List<string> stages) : IProgress<(string stage, double fraction)>
    {
        public void Report((string stage, double fraction) value) => stages.Add(value.stage);
    }

    [Fact]
    public async Task Without_the_firmware_file_a_game_cannot_be_prepared_and_says_why()
    {
        string zip = MakeGameZip("Some Game.zip", "BLUS30443");
        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            EmulatorCatalog.ById("rpcs3")!.PrepareRom!(Context(rom: zip), null, default));
        Assert.Equal(Rpcs3Setup.FirmwareMissing, ex.Message);
    }

    // ------------------------------------------------------------------ PARAM.SFO

    /// <summary>A PARAM.SFO holding the given text entries (the real file format: a header, a key table and a data table).</summary>
    internal static byte[] Sfo(params (string Key, string Value)[] entries)
    {
        List<byte> keys = new();
        List<byte> data = new();
        List<byte> table = new();
        foreach ((string? key, string? value) in entries)
        {
            int keyOffset = keys.Count;
            keys.AddRange(System.Text.Encoding.ASCII.GetBytes(key)); keys.Add(0);
            int valueOffset = data.Count;
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(value);
            data.AddRange(bytes); data.Add(0);
            table.AddRange(BitConverter.GetBytes((ushort)keyOffset));
            table.AddRange(BitConverter.GetBytes((ushort)0x0204));            // UTF-8 text
            table.AddRange(BitConverter.GetBytes((uint)(bytes.Length + 1)));
            table.AddRange(BitConverter.GetBytes((uint)(bytes.Length + 1)));
            table.AddRange(BitConverter.GetBytes((uint)valueOffset));
        }
        int keyTable = 20 + table.Count;
        int dataTable = keyTable + keys.Count;
        List<byte> file = new() { 0, (byte)'P', (byte)'S', (byte)'F' };
        file.AddRange(BitConverter.GetBytes(0x101u));
        file.AddRange(BitConverter.GetBytes((uint)keyTable));
        file.AddRange(BitConverter.GetBytes((uint)dataTable));
        file.AddRange(BitConverter.GetBytes((uint)entries.Length));
        file.AddRange(table); file.AddRange(keys); file.AddRange(data);
        return file.ToArray();
    }

    [Fact]
    public void The_title_id_is_read_from_a_param_sfo()
    {
        byte[] bytes = Sfo(("CATEGORY", "DG"), ("TITLE", "Some Game"), ("TITLE_ID", "BLUS30443"));
        Assert.Equal("BLUS30443", RommFrontend.Core.Emulators.Sfo.ReadString(bytes, "TITLE_ID"));
        Assert.Equal("Some Game", RommFrontend.Core.Emulators.Sfo.ReadString(bytes, "TITLE"));
        Assert.Null(RommFrontend.Core.Emulators.Sfo.ReadString(bytes, "MISSING"));
        Assert.Null(RommFrontend.Core.Emulators.Sfo.ReadString([1, 2, 3], "TITLE_ID"));              // not an SFO
        Assert.Null(RommFrontend.Core.Emulators.Sfo.ReadString(bytes[..30], "TITLE_ID"));            // cut short
    }

    // ------------------------------------------------------------------ ZIP games

    private static string Disc(string root, string game) => Path.Combine(root, game, "PS3_GAME");

    /// <summary>Makes the ZIP a PS3 game is usually kept as: the game's folders inside, under one top folder.</summary>
    private string MakeGameZip(string name, string titleId, string top = "Some Game [BLUS30443]")
    {
        string dir = Path.Combine(_root, "rom");
        Directory.CreateDirectory(dir);
        string zipPath = Path.Combine(dir, name);
        using (ZipArchive zip = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
        {
            void Add(string path, byte[] bytes) { using Stream s = zip.CreateEntry(path).Open(); s.Write(bytes); }
            Add($"{top}/PS3_GAME/PARAM.SFO", Sfo(("TITLE_ID", titleId)));
            Add($"{top}/PS3_GAME/USRDIR/EBOOT.BIN", [1, 2, 3]);
            Add($"{top}/PS3_DISC.SFB", [9]);
            return zipPath;
        }
    }

    [Fact]
    public async Task A_zip_game_is_unpacked_once_and_rpcs3_is_given_the_game_folder()
    {
        string zip = MakeGameZip("Some Game.zip", "BLUS30443");
        EmulatorDefinition rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        InstallFirmwareFiles(Context().InstallDir);   // the firmware is dealt with first; here it is already in place

        // before it is unpacked the path is the ZIP itself
        Assert.Equal(zip, rpcs3.ResolveRomPath!(zip));

        List<string> progress = new();
        await rpcs3.PrepareRom!(Context(rom: zip), new Progress<(string stage, double fraction)>(p => progress.Add(p.stage)), default);

        Assert.False(File.Exists(zip));                                                           // removed: the space is not taken twice
        string folder = Path.Combine(Path.GetDirectoryName(zip)!, "game", "Some Game [BLUS30443]");
        Assert.True(File.Exists(Path.Combine(folder, "PS3_GAME", "USRDIR", "EBOOT.BIN")));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(zip)!, "game.partial")));

        // from then on, the cache's path (still named after the ZIP) resolves to the game folder, which is what RPCS3 boots
        Assert.Equal(folder, rpcs3.ResolveRomPath!(zip));
        Assert.Equal("BLUS30443", Rpcs3Games.TitleId(folder));

        // and preparing again does nothing
        await rpcs3.PrepareRom!(Context(rom: rpcs3.ResolveRomPath!(zip)), null, default);
    }

    [Fact]
    public void An_iso_is_passed_to_rpcs3_as_it_is()
    {
        string iso = Path.Combine(_root, "rom", "Game.iso");
        Directory.CreateDirectory(Path.GetDirectoryName(iso)!);
        File.WriteAllText(iso, "x");
        Assert.Equal(iso, Rpcs3Games.Resolve(iso));
    }

    [Fact]
    public void A_game_already_unpacked_in_the_cache_resolves_to_the_folder_that_holds_ps3_game()
    {
        string content = Path.Combine(_root, "rom", "content", "Some Game");
        Directory.CreateDirectory(Path.Combine(content, "PS3_GAME", "USRDIR"));
        string biggest = Path.Combine(content, "PS3_GAME", "USRDIR", "data.pkd");   // the cache picks the biggest file as "the game"
        File.WriteAllText(biggest, "x");
        Assert.Equal(content, Rpcs3Games.Resolve(biggest));

        // a file beside PS3_GAME (PS3_DISC.SFB) resolves the same way
        string sfb = Path.Combine(content, "PS3_DISC.SFB");
        File.WriteAllText(sfb, "x");
        Assert.Equal(content, Rpcs3Games.Resolve(sfb));
    }

    [Fact]
    public void A_game_from_the_playstation_store_is_booted_from_its_folder()
    {
        string game = Path.Combine(_root, "psn", "NPUB30001");
        Directory.CreateDirectory(Path.Combine(game, "USRDIR"));
        File.WriteAllBytes(Path.Combine(game, "USRDIR", "EBOOT.BIN"), [1]);
        File.WriteAllBytes(Path.Combine(game, "PARAM.SFO"), Sfo(("TITLE_ID", "NPUB30001")));
        Assert.Equal(game, Rpcs3Games.BootPath(Path.Combine(_root, "psn")));
        Assert.Equal("NPUB30001", Rpcs3Games.TitleId(game));
    }

    [Fact]
    public void Something_that_is_not_a_ps3_game_has_no_boot_path()
    {
        Directory.CreateDirectory(Path.Combine(_root, "empty", "docs"));
        File.WriteAllText(Path.Combine(_root, "empty", "docs", "readme.txt"), "x");
        Assert.Null(Rpcs3Games.BootPath(Path.Combine(_root, "empty")));
    }

    // ------------------------------------------------------------------ saves

    /// <summary>A context for a game that has been unpacked, so its title ID can be read.</summary>
    private LaunchContext UnpackedGame(string titleId, int romId = 7, GamepadInfo? pad = null)
    {
        string folder = Path.Combine(_root, "rom", "game", "Game");
        Directory.CreateDirectory(Path.Combine(folder, "PS3_GAME"));
        File.WriteAllBytes(Path.Combine(folder, "PS3_GAME", "PARAM.SFO"), Sfo(("TITLE_ID", titleId)));
        return Context(rom: folder, romId: romId, pad: pad);
    }

    private static string SaveData(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "dev_hdd0", "home", "00000001", "savedata");

    private static void WriteSave(LaunchContext ctx, string folder, string file, string text, DateTime? when = null)
    {
        string path = Path.Combine(SaveData(ctx), folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        if (when is { } w) File.SetLastWriteTime(path, w);
    }

    [Fact]
    public void A_game_whose_title_id_is_known_has_a_save_folder_to_sync_and_others_have_none()
    {
        EmulatorDefinition rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        SaveItem item = Assert.Single(rpcs3.SaveItems!(UnpackedGame("BLUS30443", romId: 7)));
        Assert.True(item.IsFolder);
        Assert.Equal("rpcs3", item.Emulator);
        Assert.EndsWith(Path.Combine("saves", "rpcs3", "7", "savedata"), item.LocalPath);

        Assert.Empty(rpcs3.SaveItems!(Context(rom: Path.Combine(_root, "game.iso"))));          // an ISO: the ID can't be read
        Assert.Empty(rpcs3.SaveItems!(Context(rom: Path.Combine(_root, "never-unpacked.zip"))));
    }

    [Fact]
    public void After_a_game_closes_only_its_own_changed_save_folders_are_kept()
    {
        LaunchContext ctx = UnpackedGame("BLUS30443");
        DateTime started = DateTime.Now;
        WriteSave(ctx, "BLUS30443-AUTOSAVE", "SAVE.DAT", "progress");                              // this game, changed
        WriteSave(ctx, "BLUS30443-SLOT2", "SAVE.DAT", "old", when: started.AddHours(-3));          // this game, untouched this session
        WriteSave(ctx, "BLES01234-AUTOSAVE", "SAVE.DAT", "other game");                            // another game, changed

        Rpcs3Saves.Capture(ctx, started);

        string store = Path.Combine(_root, "saves", "rpcs3", "7", "savedata");
        Assert.Equal("progress", File.ReadAllText(Path.Combine(store, "BLUS30443-AUTOSAVE", "SAVE.DAT")));
        Assert.False(Directory.Exists(Path.Combine(store, "BLUS30443-SLOT2")));
        Assert.False(Directory.Exists(Path.Combine(store, "BLES01234-AUTOSAVE")));
    }

    [Fact]
    public void Synced_saves_are_put_back_where_rpcs3_looks_and_other_games_are_left_alone()
    {
        LaunchContext ctx = UnpackedGame("BLUS30443");
        string store = Path.Combine(_root, "saves", "rpcs3", "7", "savedata", "BLUS30443-AUTOSAVE");
        Directory.CreateDirectory(store);
        File.WriteAllText(Path.Combine(store, "SAVE.DAT"), "from the server");
        WriteSave(ctx, "BLUS30443-AUTOSAVE", "SAVE.DAT", "stale local copy");
        WriteSave(ctx, "BLES01234-AUTOSAVE", "SAVE.DAT", "other game");

        Rpcs3Saves.Restore(ctx);

        Assert.Equal("from the server", File.ReadAllText(Path.Combine(SaveData(ctx), "BLUS30443-AUTOSAVE", "SAVE.DAT")));
        Assert.Equal("other game", File.ReadAllText(Path.Combine(SaveData(ctx), "BLES01234-AUTOSAVE", "SAVE.DAT")));
    }

    [Fact]
    public void Starting_fresh_removes_this_games_saves_and_nobody_elses()
    {
        LaunchContext ctx = UnpackedGame("BLUS30443");
        WriteSave(ctx, "BLUS30443-AUTOSAVE", "SAVE.DAT", "x");
        WriteSave(ctx, "BLUS30443-SLOT2", "SAVE.DAT", "x");
        WriteSave(ctx, "BLES01234-AUTOSAVE", "SAVE.DAT", "keep me");

        Rpcs3Saves.Clear(ctx);

        Assert.False(Directory.Exists(Path.Combine(SaveData(ctx), "BLUS30443-AUTOSAVE")));
        Assert.False(Directory.Exists(Path.Combine(SaveData(ctx), "BLUS30443-SLOT2")));
        Assert.True(Directory.Exists(Path.Combine(SaveData(ctx), "BLES01234-AUTOSAVE")));
    }

    // ------------------------------------------------------------------ controller

    [Fact]
    public void The_profile_puts_player_one_on_the_connected_pad_through_the_sdl_handler()
    {
        string text = Rpcs3Controls.ProfileText(new GamepadInfo("Xbox Series X Controller", GamepadFamily.Xbox));
        string[] lines = text.Replace("\r\n", "\n").Split('\n');

        Assert.Equal("Player 1 Input:", lines[0]);
        Assert.Contains("  Handler: SDL", lines);
        Assert.Contains("  Device: \"Xbox Series X Controller 1\"", lines);             // the SDL handler numbers pads of one name from 1
        Assert.Contains("    Cross: South", lines);                                        // RPCS3's own SDL button names
        Assert.Contains("    Circle: East", lines);
        Assert.Contains("    Left Stick Left: LS X-", lines);
        Assert.Contains("    L2: LT", lines);
        Assert.Contains("    Left Stick Deadzone: 8000", lines);                           // so the stick does not drift
        Assert.Equal(1, lines.Count(l => l.StartsWith("Player ")));                        // nobody else is configured
    }

    [Fact]
    public void A_pad_name_with_quotes_cannot_break_the_profile()
    {
        string text = Rpcs3Controls.ProfileText(new GamepadInfo("Pad \"X\" \\ Pro", GamepadFamily.Other));
        Assert.Contains("  Device: \"Pad \\\"X\\\" \\\\ Pro 1\"", text);
    }

    [Fact]
    public void The_profile_is_written_where_rpcs3_reads_input_profiles_on_each_system()
    {
        GamepadInfo pad = new("Controller", GamepadFamily.Other);
        LaunchContext windows = Context(pad: pad);
        LaunchContext linux = Context(pad: pad, host: EmulatorHost.Linux);
        Assert.Equal(Path.Combine(windows.InstallDir, "config", "input_configs", "global", "romm.yml"), Rpcs3Controls.ProfilePath(windows));
        Assert.Equal(Path.Combine(linux.InstallDir, "input_configs", "global", "romm.yml"), Rpcs3Controls.ProfilePath(linux));

        EmulatorCatalog.ById("rpcs3")!.Configure!(windows);
        Assert.Contains("Handler: SDL", File.ReadAllText(Rpcs3Controls.ProfilePath(windows)));
    }

    [Fact]
    public void The_game_is_started_with_the_profile_only_when_a_controller_is_connected()
    {
        EmulatorDefinition rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        LaunchContext with = Context(pad: new GamepadInfo("Controller", GamepadFamily.Other));
        LaunchContext without = Context();

        Assert.Contains("--input-config romm", rpcs3.BuildArguments(with));
        Assert.DoesNotContain("--input-config", rpcs3.BuildArguments(without));

        rpcs3.Configure!(without);
        Assert.False(File.Exists(Rpcs3Controls.ProfilePath(without)));                     // nothing is written without a controller
    }

    [Theory]
    [InlineData("XInput Controller #1", "XInput Controller 1")]   // this app's SDL adds the position; RPCS3's own SDL names it "XInput Controller"
    [InlineData("XInput Controller #2", "XInput Controller 2")]
    [InlineData("PS4 Controller", "PS4 Controller 1")]
    [InlineData("Pad #x", "Pad #x 1")]
    public void The_pad_is_named_the_way_RPCS3_names_it(string sdlName, string expected)
        => Assert.Equal(expected, Rpcs3Controls.DeviceName(new GamepadInfo(sdlName, GamepadFamily.Xbox)));
}
