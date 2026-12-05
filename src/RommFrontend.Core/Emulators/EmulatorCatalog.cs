using RommFrontend.Core.Saves;

namespace RommFrontend.Core.Emulators;

/// <summary>Built-in emulator definitions. Standalone emulators are run in portable mode so all config lives in our install dir.</summary>
public static class EmulatorCatalog
{
    private static string Q(string s) => "\"" + s + "\"";

    private static void CopyBios(IEnumerable<string> files, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (string f in files)
        {
            string dest = Path.Combine(destDir, Path.GetFileName(f));
            if (!File.Exists(dest) || new FileInfo(dest).Length != new FileInfo(f).Length)
                File.Copy(f, dest, overwrite: true);
        }
    }

    /// <summary>A TOML literal string: single quotes, so Windows backslashes need no escaping.</summary>
    internal static string TomlPath(string path) => "'" + path + "'";

    private static void Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path)) File.WriteAllText(path, "");
    }

    // RetroArch keeps each game's saves in its own folder (by RomM id), so two games with the same file name can't clash
    // and the files are always where the sync expects them.
    /// <summary>
    /// The cores that read their firmware from a folder inside RetroArch's system folder, and that folder (checked against each core's
    /// libretro documentation). Every other core reads the system folder itself.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> FirmwareFolders = new Dictionary<string, string>
    {
        ["flycast_libretro"] = "dc",
        ["fuse_libretro"] = "fuse",
        ["fbneo_libretro"] = "fbneo",
        ["kronos_libretro"] = "kronos",
        ["same_cdi_libretro"] = Path.Combine("same_cdi", "bios"),
    };

    /// <summary>The folder inside system a firmware file belongs in for a core ("" for system itself).</summary>
    internal static string FirmwareFolder(string? core, string fileName) =>
        core is not null && FirmwareFolders.TryGetValue(core, out string? dir)
            // Kronos's two cartridge ROMs (".ic1") are looked for in system itself, not its own folder.
            && !(core == "kronos_libretro" && fileName.EndsWith(".ic1", StringComparison.OrdinalIgnoreCase))
            ? dir : "";

    /// <summary>
    /// The libretro core a launch uses, without its extension ("picodrive_libretro"), or null. Read from <see cref="LaunchContext.CorePath"/>, which
    /// is the core's real path: it is only shortened where RetroArch reads it (see BuildArguments), so the name is right under an accented folder too.
    /// </summary>
    internal static string? CoreName(LaunchContext ctx) => ctx.CorePath is null ? null : Path.GetFileNameWithoutExtension(ctx.CorePath);

    /// <summary>
    /// DOSBox Pure's core override: RetroArch reads "config/&lt;core's library name&gt;/&lt;core's library name&gt;.cfg" over retroarch.cfg
    /// whenever that core runs, and DOSBox Pure's library name is "DOSBox-pure" (dosbox_pure_libretro.cpp, retro_get_system_info).
    /// </summary>
    internal static string DosBoxPureOverrideFile(string installDir) => Path.Combine(installDir, "config", "DOSBox-pure", "DOSBox-pure.cfg");

    /// <summary>
    /// Hands DOSBox Pure the whole keyboard (DOS games and the Magnavox Odyssey). RetroArch keeps some letter keys for itself (R rewinds, I is
    /// a netplay key: config.def.keybinds.h) and doesn't pass them on, so at the DOS prompt "dir" came out as "d". Game Focus passes the whole
    /// keyboard to the core; "2" turns it on when the core asks for the keyboard (RETRO_ENVIRONMENT_SET_KEYBOARD_CALLBACK, which DOSBox Pure
    /// does; menu_driver.c and runloop.c, RetroArch 1.22.2). It blocks only hotkeys and keys mapped to the pad, so the pad's Start+Select still
    /// quits (input_driver_button_combo reads the pad's own buttons; read in the source, not tried with a pad). It is written to DOSBox Pure's
    /// core override, not retroarch.cfg, so every other core keeps whatever Game Focus the player chose; anything else in that file stays.
    /// </summary>
    private static void ApplyDosBoxPureKeyboard(string installDir)
    {
        FlatCfg over = new(DosBoxPureOverrideFile(installDir));
        over.Set("input_auto_game_focus", "2");
        over.Save();
    }

    /// <summary>
    /// Earlier versions, under a data folder with an accented letter, named the core after its short 8.3 path and so kept this game's RetroArch
    /// saves and states in folders of that name ("saves/retroarch/SNES9X~1/42"). They are moved to the folders the core's real name gives, and an
    /// old folder is taken away once empty. When a file of the same name is already there, the newer of the two is kept under that name and the
    /// other is put beside it with ".old" added, so neither is lost. Nothing happens when the core's path has no short form that differs, or when
    /// that short name could have been another core's (see <see cref="ShortNameIsOnlyThisCores"/>). Copies on the server filed under the short
    /// name are not looked for: each computer carries its own over.
    /// </summary>
    internal static void CarryOverShortNameSaves(LaunchContext ctx)
    {
        if (ctx.CorePath is null || CoreName(ctx) is not { } core || AsciiLaunchPath.ShortPathOf(ctx.CorePath) is not { } shortPath) return;
        string shortName = Path.GetFileNameWithoutExtension(shortPath);
        if (shortName.Equals(core, StringComparison.OrdinalIgnoreCase) || !ShortNameIsOnlyThisCores(core, shortName, ctx.PlatformSlug)) return;
        foreach ((string kind, string target) in new[] { ("saves", RetroArchSaveDir(ctx)), ("states", RetroArchStateDir(ctx)) })
        {
            string old = Path.Combine(ctx.Paths.Root, kind, "retroarch", shortName, ctx.RomId.ToString());
            if (!Directory.Exists(old)) continue;
            try
            {
                Directory.CreateDirectory(target);
                foreach (string file in Directory.GetFiles(old)) MoveKeepingNewer(file, Path.Combine(target, Path.GetFileName(file)));
                if (!Directory.EnumerateFileSystemEntries(old).Any()) Directory.Delete(old);
                string coreDir = Path.GetDirectoryName(old)!;
                if (!Directory.EnumerateFileSystemEntries(coreDir).Any()) Directory.Delete(coreDir);
            }
            // A file that can't be moved now stays where it is and is tried again next time; it never stops the game starting.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Moves a file to <paramref name="to"/>. If one is there already, the newer of the two ends up at <paramref name="to"/> and the older beside
    /// it as "&lt;name&gt;.old" (replacing an earlier ".old"), so a save made on either side of the short-name change is never lost.
    /// </summary>
    private static void MoveKeepingNewer(string from, string to)
    {
        if (!File.Exists(to)) { File.Move(from, to); return; }
        string kept = to + ".old";
        if (File.GetLastWriteTimeUtc(from) > File.GetLastWriteTimeUtc(to))
        {
            File.Move(to, kept, overwrite: true);
            File.Move(from, to);
        }
        else File.Move(from, kept, overwrite: true);
    }

    /// <summary>
    /// Whether a core's short 8.3 name ("SNES9X~1") can only ever have been this core's. Windows makes it from the first six letters of the long
    /// name and a number given in the order the files were made, so cores that share those letters can swap short names after a reinstall. A
    /// game's folder can only have been written by a core of the game's own platform, so the name counts as shared when another of that
    /// platform's cores in the catalog starts with the same letters (snes9x and snes9x2010 for the SNES, stella and stella2014 for the 2600),
    /// whether or not it is installed now; and when the short name isn't made from this core's own first letters (Windows hashes names once
    /// several collide).
    /// </summary>
    internal static bool ShortNameIsOnlyThisCores(string core, string shortName, string platformSlug)
    {
        int tilde = shortName.IndexOf('~');
        if (tilde <= 0) return false;
        string stem = shortName[..tilde];
        if (!core.StartsWith(stem, StringComparison.OrdinalIgnoreCase)) return false;
        if (!PlatformCatalog.RetroArchCoreOptions.TryGetValue(PlatformCatalog.Canonical(platformSlug), out string[]? cores)) return false;
        return !cores.Any(c => !c.Equals(core, StringComparison.OrdinalIgnoreCase) && c.StartsWith(stem, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Saves and resume states belong to the core that made them (two cores keep them in different formats), so a core other
    /// than the platform's original one (see <see cref="PlatformCatalog.LegacyCore"/>) has folders of its own. The original core keeps the
    /// folders it always had, so nothing already saved moves.
    /// </summary>
    private static string CoreFolder(LaunchContext ctx) =>
        CoreName(ctx) is { } core && core != PlatformCatalog.LegacyCore(ctx.PlatformSlug) ? core : "";

    private static string RetroArchSaveDir(LaunchContext ctx) => Path.Combine(ctx.Paths.Root, "saves", "retroarch", CoreFolder(ctx), ctx.RomId.ToString());
    private static string RetroArchStateDir(LaunchContext ctx) => Path.Combine(ctx.Paths.Root, "states", "retroarch", CoreFolder(ctx), ctx.RomId.ToString());

    /// <summary>
    /// What the server files RetroArch's saves under: the core's plain name ("genesis_plus_gx", "picodrive"), the way RomM's web
    /// player does, so each core's progress stays apart on the server and the browser and this app share it.
    /// </summary>
    internal static string RetroArchIdentity(LaunchContext ctx) => EmulatorManager.RetroArchIdentityFor(CoreName(ctx));

    /// <summary>What the usual core was filed under before every core was named: still recognised on the server.</summary>
    internal static string? RetroArchLegacyIdentity(LaunchContext ctx) => CoreFolder(ctx).Length == 0 ? "retroarch" : null;

    internal static IReadOnlyList<SaveItem> RetroArchSaves(LaunchContext ctx)
    {
        // An Odyssey game is started from a batch file of fixed name, which RetroArch names its saves after (see OdysseyGame.SaveName).
        string name = OdysseyGame.Applies(ctx) ? OdysseyGame.SaveName : Path.GetFileNameWithoutExtension(ctx.RomPath);
        string? core = CoreName(ctx);
        string identity = RetroArchIdentity(ctx);
        string? legacy = RetroArchLegacyIdentity(ctx);
        string? former = EmulatorManager.RetroArchFormerIdentityFor(core);
        return
        [
            new SaveItem("autosave", SaveKind.Save, Path.Combine(RetroArchSaveDir(ctx), name + ".srm"), identity, core, LegacyEmulator: legacy, FormerEmulator: former),
            new SaveItem("autostate", SaveKind.State, Path.Combine(RetroArchStateDir(ctx), name + ".state.auto"), identity, core, LegacyEmulator: legacy, FormerEmulator: former,
                ServerBaseName: ctx.GameName ?? name),   // filed on the server the way RomM's player names its states
        ];
    }

    public static readonly EmulatorDefinition RetroArch = new()
    {
        Id = "retroarch",
        Name = "RetroArch",
        IsRetroArch = true,
        Options = EmulatorOptionCatalog.RetroArch,
        ConfigFile = ctx => Path.Combine(ctx.InstallDir, "retroarch.cfg"),
        ConfigFormat = ConfigFormat.Flat,
        Source = new LibretroStable("windows"),
        ExeName = "retroarch.exe",
        ApproxSize = "~200 MB",
        // The Linux package is an AppImage plus a ".home" folder that holds RetroArch's own assets (its portable home).
        // The AppImage is unpacked once when installing; "AppRun" is then the program.
        Linux = new LinuxBuild(new LibretroStable("linux"),
            "AppRun", AppImage: "RetroArch-Linux-x86_64.AppImage", ApproxSize: "~190 MB"),
        Platforms = PlatformCatalog.RetroArchCores.Keys.ToArray(),
        Resume = ResumeSupport.Yes("Saves a state when you quit and loads it when the game starts."),
        Configure = ctx =>
        {
            // Each core's firmware goes in the folder that core reads (see FirmwareFolders) and nowhere else; most read system itself.
            foreach (IGrouping<string, string> group in ctx.BiosFiles.GroupBy(f => FirmwareFolder(CoreName(ctx), Path.GetFileName(f))))
                CopyBios(group, group.Key.Length == 0 ? Path.Combine(ctx.InstallDir, "system") : Path.Combine(ctx.InstallDir, "system", group.Key));
            FlatCfg cfg = new(Path.Combine(ctx.InstallDir, "retroarch.cfg"));
            cfg.Set("video_fullscreen", "true");
            cfg.Set("video_windowed_fullscreen", "true");
            cfg.Set("system_directory", Path.Combine(ctx.InstallDir, "system"));
            cfg.Set("savefile_directory", RetroArchSaveDir(ctx));
            cfg.Set("savestate_directory", RetroArchStateDir(ctx));
            cfg.Set("sort_savefiles_enable", "false");
            cfg.Set("sort_savestates_enable", "false");
            // Save the game's state when it is closed and pick it up again on the next start, so play resumes where it stopped.
            cfg.Set("savestate_auto_save", ctx.ResumeEnabled ? "true" : "false");
            cfg.Set("savestate_auto_load", ctx.ResumeEnabled ? "true" : "false");
            // RetroArch's default WASAPI driver fails on devices that expose only a multichannel (e.g. 7.1)
            // shared-mode format: audio is then disabled, nothing throttles the core, and games run far too fast.
            // XAudio2 negotiates stereo through Windows' mixer and works on those devices.
            // (On Linux the default driver choice - PipeWire, PulseAudio or ALSA, whichever is there - is right.)
            if (!ctx.Host.IsLinux) cfg.Set("audio_driver", "xaudio");
            cfg.Set("audio_enable", "true");
            cfg.Set("audio_mute_enable", "false");
            cfg.Set("audio_sync", "true");   // audio pacing keeps emulation at the correct speed
            cfg.Set("video_vsync", "true");
            // The SDL2 joypad driver (the stable build has no SDL3 one) recognises real gamepads (Xbox, DualShock/DualSense, Switch Pro) and lists
            // them ahead of other joystick-class devices such as vJoy, flight sticks and throttles. With the
            // default DirectInput driver those devices take player 1 and the actual pad ends up as player 2,
            // so games appear to ignore it. RetroArch falls back to XInput/DirectInput if the driver can't start.
            // (Linux keeps its default, udev, which lists real gamepads in order and needs no extra library.)
            if (!ctx.Host.IsLinux) cfg.Set("input_joypad_driver", RetroArchControls.JoypadDriver);
            cfg.Set("input_autodetect_enable", "true");
            cfg.Set("config_save_on_exit", "false");
            cfg.Set("quit_press_twice", "false");
            cfg.Set("menu_driver", "ozone");
            cfg.Set("input_quit_gamepad_combo", "2"); // Start+Select exits
            cfg.Set("libretro_directory", Path.Combine(ctx.InstallDir, "cores"));
            cfg.Set("libretro_info_path", Path.Combine(ctx.InstallDir, "info"));
            // The log RetroArch is asked to write (see BuildArguments) holds only errors and warnings, so it stays small however long the game runs,
            // and says why a core stopped when the app is told nothing else (see EmulatorFailure).
            cfg.Set("frontend_log_level", "2");
            cfg.Set("libretro_log_level", "2");
            // RetroArch's "config" folder, where it reads a core's overrides and its options (DOSBox Pure's Game Focus below, OdysseyGame's
            // and CpcCartridge's options). This is already its own folder on Windows; on Linux it would be under the player's home instead.
            cfg.Set("rgui_config_directory", Path.Combine(ctx.InstallDir, "config"));
            RetroArchControls.ApplyDevice(ctx, cfg);
            RetroArchControls.Apply(ctx, cfg);
            cfg.Save();
            if (DosGames.IsCore(CoreName(ctx))) ApplyDosBoxPureKeyboard(ctx.InstallDir);
            // Caprice32 runs a CPC Plus cartridge only on the 6128+ model, in 24-bit colour (see CpcCartridge).
            if (CoreName(ctx) == "cap32_libretro") CpcCartridge.ApplyCoreOptions(ctx.InstallDir, CpcCartridge.IsCartridge(ctx.RomPath));
            CarryOverShortNameSaves(ctx);
            Directory.CreateDirectory(RetroArchSaveDir(ctx));
            Directory.CreateDirectory(RetroArchStateDir(ctx));
        },
        // A Magnavox Odyssey game is played by Odyemu inside DOSBox Pure: Odyemu is fetched once and the game's folder is made (see OdysseyGame).
        // A GOG DOS game kept in one folder of its ZIP is unpacked, so that folder can be drive C: (see DosGames).
        PrepareRom = (ctx, progress, ct) => OdysseyGame.Applies(ctx) ? OdysseyGame.PrepareAsync(ctx, progress, ct)
            : DosGames.Applies(ctx) ? DosGames.PrepareAsync(ctx, progress, ct) : Task.CompletedTask,
        PrepareRomPlatforms = [OdysseyGame.Platform, DosGames.Platform],   // so no other RetroArch game builds a launch context for nothing
        SaveItems = RetroArchSaves,
        BuildArguments = ctx =>
        {
            // Caprice32 only loads a cartridge as ".cpr", so a raw dump is wrapped as one first. An Odyssey game starts from the batch file made for it.
            string game = CoreName(ctx) == "cap32_libretro" ? CpcCartridge.Launchable(ctx.RomPath)
                : OdysseyGame.Applies(ctx) ? AsciiLaunchPath.Resolve(OdysseyGame.StartFile(ctx)) : ctx.RomPath;   // made readable as the game path is (BuildContext)
            string args = $"-L {Q(AsciiLaunchPath.Resolve(ctx.CorePath!))} --fullscreen --verbose --log-file {Q(Path.Combine(ctx.InstallDir, "retroarch-last.log"))} {Q(game)}";
            // The Linux AppImage would otherwise read and write its settings under the user's home folder instead of ours.
            return ctx.Host.IsLinux ? $"--config {Q(Path.Combine(ctx.InstallDir, "retroarch.cfg"))} {args}" : args;
        },
    };

    public static readonly IReadOnlyList<EmulatorDefinition> Standalone =
    [
        new()
        {
            Id = "duckstation", Name = "DuckStation", ApproxSize = "~30 MB",
            Options = EmulatorOptionCatalog.DuckStation,
            ConfigFile = ctx => Path.Combine(ctx.InstallDir, "settings.ini"),
            Source = new GitHubAsset("stenzek/duckstation", @"^duckstation-windows-x64-release\.zip$"),
            ExeName = "duckstation-qt-x64-ReleaseLTCG.exe",
            Linux = new LinuxBuild(new GitHubAsset("stenzek/duckstation", @"^DuckStation-x64\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~90 MB",
                DataLinks: [new(XdgBase.Data, "duckstation")]),
            Platforms = ["psx"],
            Resume = ResumeSupport.Yes("Saves a state when you quit and loads it when the game starts."),
            Configure = ctx =>
            {
                Touch(Path.Combine(ctx.InstallDir, "portable.txt"));
                CopyBios(ctx.BiosFiles, Path.Combine(ctx.InstallDir, "bios"));
                IniFile ini = new(Path.Combine(ctx.InstallDir, "settings.ini"));
                ini.Set("Main", "SetupWizardIncomplete", "false");
                ini.Set("Main", "StartFullscreen", "true");
                ini.Set("AutoUpdater", "CheckAtStartup", "false");   // the app checks for emulator updates itself
                ini.Set("BIOS", "SearchDirectory", "bios");
                // One memory card per game (named after the game file) so each RomM game has its own save to sync,
                // and a resume state saved when the game closes.
                ini.Set("MemoryCards", "Card1Type", "PerGameFileTitle");
                ini.Set("Main", "SaveStateOnExit", ctx.ResumeEnabled ? "true" : "false");
                ini.Set("Main", "ConfirmPowerOff", "false"); // closing the game (or the controller quit combo) shouldn't ask "are you sure?"
                DuckStationControls.Apply(ini); // the setup wizard is skipped, so map the controller ourselves
                DuckStationControls.ApplyChoices(ini, ctx); // and anything the player set up for their pad
                ini.Save();
            },
            SaveItems = EmulatorSaves.DuckStation,
            CaptureSaves = EmulatorSaves.DuckStationCapture,
            BuildArguments = ctx =>
                ctx.ResumeEnabled && File.Exists(EmulatorSaves.DuckStationResume(ctx))
                    ? $"-batch -fullscreen -statefile {Q(EmulatorSaves.DuckStationResume(ctx))} -- {Q(ctx.RomPath)}"   // pick up where it was left
                    : $"-batch -fullscreen -- {Q(ctx.RomPath)}",
        },
        new()
        {
            Id = "pcsx2", Name = "PCSX2", ApproxSize = "~100 MB",
            Options = EmulatorOptionCatalog.Pcsx2,
            ConfigFile = ctx => Pcsx2Setup.IniPath(ctx.InstallDir),
            Source = new GitHubAsset("PCSX2/pcsx2", @"windows-x64-Qt\.7z$"),
            ExeName = "pcsx2-qt.exe",
            Linux = new LinuxBuild(new GitHubAsset("PCSX2/pcsx2", @"linux-appimage-x64-Qt\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~60 MB",
                DataLinks: [new(XdgBase.Config, "PCSX2")]),
            Platforms = ["ps2"],
            Resume = ResumeSupport.Yes("Saves a state when you quit and loads it when the game starts."),
            Configure = ctx =>
            {
                Touch(Path.Combine(ctx.InstallDir, "portable.txt"));
                CopyBios(ctx.BiosFiles, Path.Combine(ctx.InstallDir, "bios"));
            },
            // PCSX2 rejects a settings file it didn't write ("settings failed to load, or are the incorrect version"), so on a
            // first run it is started once, out of sight, to write its own defaults, and the app's settings go on top of those.
            Prepare = async (ctx, ct) =>
            {
                await Pcsx2Setup.EnsureBaseConfigAsync(ctx.ExePath, ctx.InstallDir, ct, environment: ctx.ProcessEnvironment);
                Pcsx2Setup.Patch(ctx);
            },
            SaveItems = EmulatorSaves.Pcsx2,
            CaptureSaves = EmulatorSaves.Pcsx2Capture,
            BuildArguments = ctx =>
                ctx.ResumeEnabled && File.Exists(EmulatorSaves.Pcsx2Resume(ctx))
                    ? $"-batch -fullscreen -statefile {Q(EmulatorSaves.Pcsx2Resume(ctx))} -- {Q(ctx.RomPath)}"
                    : $"-batch -fullscreen -- {Q(ctx.RomPath)}",
        },
        new()
        {
            Id = "dolphin", Name = "Dolphin", ApproxSize = "~25 MB",
            Options = EmulatorOptionCatalog.Dolphin,
            Source = new DolphinLatest(),
            ExeName = "Dolphin.exe",
            // The AppImage is built by the Dolphin team and listed in the same feed. Its settings and data (Config, GC, Wii,
            // StateSaves) are the same "User" folder layout the Windows portable build uses, so they are linked to it.
            Linux = new LinuxBuild(new DolphinLatest(@"-x64\.AppImage$", "Linux x64 (AppImage)"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~95 MB",
                DataLinks: [new(XdgBase.Config, "dolphin-emu", "User/Config"), new(XdgBase.Data, "dolphin-emu", "User")]),
            Platforms = ["ngc", "wii"],
            Resume = ResumeSupport.No("Dolphin can load a save state when it starts but has no way to save one when you quit, so the app can't keep a resume point for it yet."),
            Configure = ctx =>
            {
                Touch(Path.Combine(ctx.InstallDir, "portable.txt"));
                IniFile ini = new(Path.Combine(ctx.InstallDir, "User", "Config", "Dolphin.ini"));
                ini.Set("Display", "Fullscreen", "True");
                ini.Set("Interface", "ConfirmStop", "False");
                ini.Set("Interface", "UsePanicHandlers", "False");
                ini.Set("AutoUpdate", "UpdateTrack", "");   // no update track: Dolphin does not look for updates (the app does)
                DolphinSaves.Configure(ctx, ini);   // a memory card of its own for each GameCube game
                ini.Save();
                DolphinControls.Apply(ctx);       // a fresh Dolphin has no controller mapped
                DolphinControls.ApplyWiimote(ctx);   // and Wii games need a Wii Remote
            },
            SaveItems = DolphinSaves.Items,
            BuildArguments = ctx => $"--batch --exec={Q(ctx.RomPath)}",
        },
        new()
        {
            Id = "ppsspp", Name = "PPSSPP", ApproxSize = "~40 MB",
            Options = EmulatorOptionCatalog.Ppsspp,
            ConfigFile = ctx => Path.Combine(ctx.InstallDir, "memstick", "PSP", "SYSTEM", "ppsspp.ini"),
            Source = new GitHubAsset("hrydgard/ppsspp", @"Windows-x64\.zip$"),
            ExeName = "PPSSPPWindows64.exe",
            Linux = new LinuxBuild(new GitHubAsset("hrydgard/ppsspp", @"anylinux-x86_64\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~50 MB",
                DataLinks: [new(XdgBase.Config, "ppsspp", "memstick")]),
            Platforms = ["psp"],
            Resume = ResumeSupport.No("PPSSPP has save states, but the app has no way to make it save one when you quit or load one when it starts, so resume isn't available yet."),
            Configure = ctx =>
            {
                IniFile ini = new(Path.Combine(ctx.InstallDir, "memstick", "PSP", "SYSTEM", "ppsspp.ini"));
                ini.Set("General", "FirstRun", "False");
                ini.Set("General", "CheckForNewVersion", "False");
                ini.Set("Graphics", "FullScreen", "True");
                ini.Save();
                PpssppControls.Apply(ctx, Path.Combine(ctx.InstallDir, "memstick", "PSP", "SYSTEM", "controls.ini"));   // the player's own controls for an Xbox-style pad
            },
            SaveItems = EmulatorSaves.Ppsspp,
            RestoreSaves = EmulatorSaves.PpssppRestore,
            ClearSaves = EmulatorSaves.PpssppClear,
            CaptureSaves = EmulatorSaves.PpssppCapture,
            InstallDlc = async (ctx, dir, ct) => { await PpssppDlc.InstallAsync(ctx, dir, ct); return null; },
            BuildArguments = ctx => $"{Q(ctx.RomPath)} --fullscreen",
        },
        new()
        {
            Id = "melonds", Name = "melonDS", ApproxSize = "~15 MB",
            Options = EmulatorOptionCatalog.MelonDs,
            ConfigFile = ctx => Path.Combine(ctx.InstallDir, "melonDS.toml"),
            Source = new GitHubAsset("melonDS-emu/melonDS", @"windows-x86_64\.zip$"),
            ExeName = "melonDS.exe",
            Linux = new LinuxBuild(new GitHubAsset("melonDS-emu/melonDS", @"appimage-x86_64\.zip$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~35 MB",
                DataLinks: [new(XdgBase.Config, "melonDS")]),
            Platforms = ["nds"],
            Resume = ResumeSupport.No("melonDS has save states, but the app has no way to make it save one when you quit or load one when it starts, so resume isn't available yet."),
            Configure = ctx =>
            {
                CopyBios(ctx.BiosFiles, ctx.InstallDir); // bios7/bios9/firmware.bin next to exe (portable)
                IniFile ini = new(Path.Combine(ctx.InstallDir, "melonDS.toml"));
                MelonDsControls.Apply(ctx, ini);       // a fresh melonDS has no controller buttons assigned
                MelonDsControls.ApplyUserName(ctx, ini);   // and calls the DS user "melonDS"
                ini.Save();
            },
            SaveItems = EmulatorSaves.MelonDs,
            BuildArguments = ctx => $"-f {Q(ctx.RomPath)}",
        },
        new()
        {
            Id = "azahar", Name = "Azahar (3DS)", ApproxSize = "~60 MB",
            Options = EmulatorOptionCatalog.Azahar,
            ConfigFile = ctx => Path.Combine(ctx.InstallDir, "user", "config", "qt-config.ini"),
            ConfigFormat = ConfigFormat.QtIni,
            Source = new GitHubAsset("azahar-emu/azahar", @"^azahar-windows-msvc-[\d.]+\.zip$"),
            ExeName = "azahar.exe",
            Linux = new LinuxBuild(new GitHubAsset("azahar-emu/azahar", @"^azahar\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~100 MB",
                DataLinks: [new(XdgBase.Config, "azahar-emu", "user/config"), new(XdgBase.Data, "azahar-emu", "user")]),
            Platforms = ["3ds"],
            // Azahar's own developers say save states are for short-term use only (an Azahar update can make older ones unusable),
            // so only the game's own saves are synced: https://azahar-emu.org/blog/understanding-save-states/
            Resume = ResumeSupport.No("Azahar's developers say save states are only for short-term use: an Azahar update can make older ones unusable, so they must not replace in-game saves. Only the game's own saves are synced."),
            Configure = ctx =>
            {
                string sysdata = Path.Combine(ctx.InstallDir, "user", "sysdata"); // portable mode keeps everything beside the exe
                Directory.CreateDirectory(sysdata);
                AzaharKeys.Install(ctx.BiosFiles, sysdata);   // used for system files some games need; not for the game itself
                // Gamepad controls and no exit confirmation, which a fresh Azahar lacks.
                IniFile config = new(Path.Combine(ctx.InstallDir, "user", "config", "qt-config.ini"));
                AzaharControls.Apply(config, ctx);
                // The app checks for emulator updates itself; Azahar's own start-up check is off.
                config.Set("UI", @"Updater\check_for_update_on_start\default", "false");
                config.Set("UI", @"Updater\check_for_update_on_start", "false");
                config.Save();
            },
            // Azahar refuses any game whose header says "encrypted" (it opens, finds nothing to run, and shows no error).
            PrepareRom = (ctx, progress, ct) => Task.Run(() =>
            {
                if (N3dsRom.IsEncrypted(ctx.RomPath) != true) return;
                string sysdata = Path.Combine(ctx.InstallDir, "user", "sysdata");
                progress?.Report(("Preparing the 3DS game", double.NaN));
                N3dsDecryptor.Outcome outcome = N3dsDecryptor.Prepare(ctx.RomPath, () =>
                {
                    string keysFile = AzaharKeys.FindKeysFile(ctx.BiosFiles, sysdata) ?? throw new InvalidOperationException(AzaharKeys.MissingKeysMessage);
                    return N3dsKeys.Load(keysFile, AzaharKeys.FindSeedDb(ctx.BiosFiles, sysdata));
                }, new Progress<double>(f => progress?.Report(("Decrypting the 3DS game", f))), ct);
                if (N3dsRom.IsEncrypted(ctx.RomPath) == true)
                    throw new InvalidOperationException("The 3DS game could not be prepared for Azahar.");
                _ = outcome;
            }, ct),
            // Azahar never opens its window on a PC with some DirectInput game devices attached (flight sticks, vJoy, throttles):
            // SDL stalls while listing them. Xbox pads still work through XInput and PlayStation pads through SDL's own HID driver.
            Environment = new Dictionary<string, string> { ["SDL_DIRECTINPUT_ENABLED"] = "0" },
            // The game's cartridge save and extra data are synced; no save state is (see Resume above).
            SaveItems = EmulatorSaves.Azahar,
            // Azahar only treats the LAST argument as the game, so options must come first ("game -f" never loaded the game or went fullscreen).
            BuildArguments = ctx => $"-f {Q(ctx.RomPath)}",
        },
        new()
        {
            Id = "cemu", Name = "Cemu (Wii U)", ApproxSize = "~25 MB",
            Options = EmulatorOptionCatalog.Cemu,
            ConfigFile = ctx => CemuSetup.SettingsFile(Path.Combine(ctx.InstallDir, "portable")),
            ConfigFormat = ConfigFormat.Xml,
            Source = new GitHubAsset("Cemu-Project/Cemu", @"windows-x64\.zip$"),
            ExeName = "Cemu.exe",
            Linux = new LinuxBuild(new GitHubAsset("Cemu-Project/Cemu", @"x86_64\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~60 MB",
                DataLinks: [new(XdgBase.Config, "Cemu", "portable"), new(XdgBase.Data, "Cemu", "portable")]),
            Platforms = ["wiiu"],
            Resume = ResumeSupport.No("Cemu has no save states (a Wii U state would be over 1 GB and its developers don't plan to add them)."),
            // A settings file before the first start spares a controller player Cemu's "Getting started" window (see CemuSetup).
            Configure = ctx =>
            {
                string portable = Path.Combine(ctx.InstallDir, "portable");
                CemuSetup.EnsureSettings(portable);                      // settings (with sound on the default device) before the first start
                CemuSetup.InstallKeys(ctx.BiosFiles, portable);          // the server's keys.txt, which decrypts disc images
                CemuControls.Apply(ctx, portable);                       // player 1's Wii U Pro Controller on the pad in use
            },
            // Saves live in the emulated Wii U storage shared by every game: staged into a per-game store and synced as one zip.
            SaveItems = CemuSaves.Items,
            RestoreSaves = CemuSaves.Restore,
            ClearSaves = CemuSaves.Clear,
            CaptureSaves = CemuSaves.Capture,
            BuildArguments = ctx => $"-f -g {Q(ctx.RomPath)}",
        },
        new()
        {
            // xemu runs on real console files, which the user provides (on the server as the Xbox platform's firmware):
            // the MCPX boot ROM, a modified BIOS and a hard disk image. The disk is copied in once and then left alone,
            // because the Xbox keeps its game saves on it.
            Id = "xemu", Name = "xemu (Xbox)", ApproxSize = "~12 MB",
            Options = EmulatorOptionCatalog.Xemu,
            ConfigFile = ctx => Path.Combine(ctx.InstallDir, "xemu.toml"),
            Source = new GitHubAsset("xemu-project/xemu", @"^xemu-win-x86_64-release\.zip$"),
            ExeName = "xemu.exe",
            Linux = new LinuxBuild(new GitHubAsset("xemu-project/xemu", @"^xemu-[\d.]+-x86_64\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~20 MB",
                DataLinks: [new(XdgBase.Data, "xemu/xemu")]),
            Platforms = ["xbox"],
            Resume = ResumeSupport.No("xemu's snapshots cover the whole Xbox hard disk, not one game, and can only be taken from its menu, so the app can't keep one for each game."),
            CheckFirmware = (files, _) => XboxFiles.Classify(files).Problem(),
            SaveItems = EmulatorSaves.Xemu,
            Configure = ctx =>
            {
                XboxFiles xbox = XboxFiles.Classify(ctx.BiosFiles);
                if (xbox.Problem() is { } problem) throw new InvalidOperationException(problem);

                string dir = Path.Combine(ctx.InstallDir, "xbox");
                Directory.CreateDirectory(dir);
                CopyBios([xbox.Mcpx!, xbox.Bios!], dir);
                // Each game gets a hard disk image of its own, started from the server's blank one, because the Xbox keeps
                // its saves on the disk: that makes a game's saves a single file that can be synced on its own.
                string hdd = EmulatorSaves.XemuDisk(ctx);
                if (!File.Exists(hdd)) File.Copy(xbox.Hdd!, hdd); // never overwrite: it holds the saves

                Touch(Path.Combine(ctx.InstallDir, "xemu.toml")); // an xemu.toml beside the exe turns on portable mode
                IniFile toml = new(Path.Combine(ctx.InstallDir, "xemu.toml"));
                toml.Set("general", "show_welcome", "false");
                toml.Set("general.updates", "check", "false");   // the app checks for emulator updates itself
                toml.Set("general", "skip_boot_anim", "true");
                toml.Set("display.window", "fullscreen_on_startup", "true");
                toml.Set("sys.files", "bootrom_path", TomlPath(Path.Combine(dir, Path.GetFileName(xbox.Mcpx!))));
                toml.Set("sys.files", "flashrom_path", TomlPath(Path.Combine(dir, Path.GetFileName(xbox.Bios!))));
                toml.Set("sys.files", "hdd_path", TomlPath(hdd));
                toml.Save();
                XemuControls.Apply(ctx);   // and the player's own controls for the pad, when they have set some
            },
            BuildArguments = ctx => $"-full-screen -dvd_path {Q(ctx.RomPath)}",
        },
        new()
        {
            // The same Xenia build Xenia Manager installs by default (Canary), driven directly so it fits the fullscreen,
            // controller-first flow. It needs no console files. On Windows it keeps its config next to the exe.
            // Like Xenia Manager, it also fetches the community per-game settings; Xenia applies them by title ID.
            Id = "xenia", Name = "Xenia Canary (Xbox 360)", ApproxSize = "~5 MB",
            Options = EmulatorOptionCatalog.Xenia,
            // Builds are published here; xenia-canary-releases stopped at March 2026.
            Source = new GitHubAsset("xenia-canary/xenia-canary", @"^xenia_canary_windows.*\.7z$"),
            ExeName = "xenia_canary.exe",
            // The Linux package is an AppImage, unpacked at install like the others (see BuildArguments for where it keeps its files).
            Linux = new LinuxBuild(new GitHubAsset("xenia-canary/xenia-canary", @"^xenia_canary_linux.*\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~17 MB",
                OldDataFolder: "build/bin/Linux/Release", OldExeName: "xenia_canary"),   // where the tar.xz package used up to 1.0.2-rc.1.1 unpacked to
            Platforms = ["xbox360"],
            Resume = ResumeSupport.No("Xenia has no save states, so there is nothing to resume from."),
            Configure = ctx =>
            {
                Touch(Path.Combine(ctx.InstallDir, "portable.txt"));
                IniFile toml = new(Path.Combine(ctx.InstallDir, "xenia-canary.config.toml"));
                toml.Set("General", "discord", "false");
                // On Linux it otherwise writes a .desktop file and icon into the home folder (desktop_entry_gtk.cc, read at 60622f44).
                if (ctx.Host.IsLinux) toml.Set("General", "desktop_entry", "false");
                // Xenia's controller hotkeys make Y toggle fullscreen and the d-pad change titles mid-game, so keep them off.
                toml.Set("General", "controller_hotkeys", "false");
                toml.Set("Display", "fullscreen", "true");
                XeniaControls.Apply(ctx, toml);
                // An Xbox Live Arcade game starts unlicensed (a trial) without license_mask = 1.
                XeniaLicense.Apply(toml, ctx.RomPath);

                // Games only save with a signed-in profile: reuse one that exists, else make an offline one, and log it in.
                string xuid = XeniaProfile.EnsureProfile(Path.Combine(ctx.InstallDir, "content"), XeniaProfile.SanitizeGamertag(ctx.PlayerName));
                if (string.IsNullOrEmpty(toml.Get("Profiles", "logged_profile_slot_0_xuid")?.Trim('"', '\'')))
                    toml.Set("Profiles", "logged_profile_slot_0_xuid", "\"" + xuid + "\"");
                toml.Save();
            },
            SaveItems = EmulatorSaves.Xenia,
            RestoreSaves = EmulatorSaves.XeniaRestore,
            ClearSaves = EmulatorSaves.XeniaClear,
            CaptureSaves = EmulatorSaves.XeniaCapture,
            Prepare = (ctx, ct) => XeniaGameConfigs.EnsureAsync(Path.Combine(ctx.InstallDir, "config"), ct),
            // Xenia reads a disc image, a default.xex or an arcade package: a ZIP is unpacked, and a playlist gives way to the default.xex beside it.
            ResolveRomPath = XeniaGames.Resolve,
            PrepareRom = XeniaGames.PrepareAsync,
            // Downloadable content from the server's dlc folder, and title updates from its update folder, are unpacked into Xenia's content folder, after being checked (see XeniaDlc).
            InstallDlc = XeniaDlc.InstallAsync,
            // A current build keeps the language in its own settings file and refuses the switch.
            LacksOption = (exe, option) => option == "language" && (exe is null || XeniaBuild.HasChangedSwitches(exe)),
            FitOptions = (ctx, chosen) => chosen.Length == 0 ? chosen : XeniaBuild.FitArguments(chosen, XeniaBuild.HasChangedSwitches(ctx.ExePath)),
            UpdatesWithDlc = true,   // a title update is installed the same way, from the game's update folder on the server
            LaunchEnvironment = XeniaControls.Environment,
            // On Linux it is told where to keep its files (portable.txt and APPDIR don't do it when a parent of the install is a link).
            BuildArguments = ctx => $"{Q(ctx.RomPath)} --fullscreen=true" + (ctx.Host.IsLinux ? $" --storage_root={Q(ctx.InstallDir)}" : ""),
        },
        new()
        {
            Id = "rpcs3", Name = "RPCS3 (PS3)", ApproxSize = "~40 MB",
            Options = EmulatorOptionCatalog.Rpcs3,
            ConfigFile = Rpcs3Setup.ConfigFile,
            ConfigFormat = ConfigFormat.Yaml,
            Source = new GitHubAsset("RPCS3/rpcs3-binaries-win", @"win64_msvc\.7z$"),
            ExeName = "rpcs3.exe",
            Linux = new LinuxBuild(new GitHubAsset("RPCS3/rpcs3-binaries-linux", @"_linux64\.AppImage$"), "AppRun", AppImage: "*.AppImage", ApproxSize: "~80 MB",
                DataLinks: [new(XdgBase.Config, "rpcs3")]),
            Platforms = ["ps3"],
            Resume = ResumeSupport.No("RPCS3's save states can't be made automatically when a game closes, and a big RPCS3 update can stop older ones from loading, so a resume point could be lost."),
            // PS3 "BIOS" is the official PS3UPDAT.PUP; RPCS3 must install it once before games run.
            CheckFirmware = Rpcs3Setup.CheckFirmware,
            Configure = Rpcs3Setup.Configure,
            Prepare = (ctx, ct) => Rpcs3Setup.PrepareAsync(ctx, ct),
            // A game is usually one ZIP holding the game's folders: it is unpacked once and RPCS3 is given the game folder.
            ResolveRomPath = Rpcs3Games.Resolve,
            // While the preparing screen is showing: the firmware (once, with no windows), then the game's ZIP.
            PrepareRom = async (ctx, progress, ct) =>
            {
                await Rpcs3Setup.EnsureFirmwareAsync(ctx, progress, ct);
                await Rpcs3Games.PrepareAsync(ctx, progress, ct);
            },
            SaveItems = Rpcs3Saves.Items,
            RestoreSaves = Rpcs3Saves.Restore,
            ClearSaves = Rpcs3Saves.Clear,
            CaptureSaves = Rpcs3Saves.Capture,
            BuildArguments = ctx => $"--no-gui --fullscreen{Rpcs3Controls.Argument(ctx)} {Q(ctx.RomPath)}",
        },
    ];

    public static IEnumerable<EmulatorDefinition> All => Standalone.Prepend(RetroArch);

    public static EmulatorDefinition? ById(string id) => All.FirstOrDefault(e => e.Id == id);

    /// <summary>
    /// Every emulator (and for RetroArch every core) that can play a platform on this system, the default first: a standalone
    /// emulator comes before RetroArch. These are the only things a player can choose from.
    /// </summary>
    public static IReadOnlyList<EmulatorChoiceInfo> ChoicesFor(string platformSlug, EmulatorHost? host = null)
    {
        host ??= EmulatorHost.Current;
        string key = PlatformCatalog.Canonical(platformSlug);
        List<EmulatorChoiceInfo> list = new();
        foreach (EmulatorDefinition? e in Standalone.Where(e => e.Platforms.Contains(key) && e.IsAvailableOn(host)))
            list.Add(new(new EmulatorChoice(e.Id), e, e.Name, list.Count == 0));
        if (RetroArch.IsAvailableOn(host) && PlatformCatalog.RetroArchCoreOptions.TryGetValue(key, out string[]? cores))
            foreach (string core in cores)
                list.Add(new(new EmulatorChoice(RetroArch.Id, core), RetroArch, "RetroArch \u00b7 " + PlatformCatalog.CoreLabel(core), list.Count == 0));
        return list;
    }

    /// <summary>The valid choice a stored setting stands for, or null (nothing stored, or no longer valid).</summary>
    public static EmulatorChoiceInfo? Match(IReadOnlyList<EmulatorChoiceInfo> valid, string? key)
    {
        if (EmulatorChoice.Parse(key) is not { } wanted) return null;
        // a choice stored as just "retroarch" (how it was written before cores could be chosen) means RetroArch's usual core
        return valid.FirstOrDefault(c => c.Choice == wanted)
               ?? (wanted.Core is null ? valid.FirstOrDefault(c => c.Choice.EmulatorId == wanted.EmulatorId) : null);
    }

    /// <summary>
    /// The emulator that will play a game: its own choice, else its platform's, else the default. A choice that is not valid
    /// for the platform on this system (an old setting, or a file edited by hand) is ignored.
    /// </summary>
    public static EmulatorChoiceInfo? Resolve(string platformSlug, string? gameChoice, string? platformChoice, EmulatorHost? host = null)
    {
        IReadOnlyList<EmulatorChoiceInfo> valid = ChoicesFor(platformSlug, host);
        return Match(valid, gameChoice) ?? Match(valid, platformChoice) ?? valid.FirstOrDefault();
    }

    /// <summary>Picks the emulator for a platform: the platform's choice if it is valid, else the default.</summary>
    public static EmulatorDefinition? ForPlatform(string platformSlug, IReadOnlyDictionary<string, string>? overrides = null, EmulatorHost? host = null) =>
        Resolve(platformSlug, null, overrides is not null && overrides.TryGetValue(platformSlug, out string? c) ? c : null, host)?.Emulator;
}
