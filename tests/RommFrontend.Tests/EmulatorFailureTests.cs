using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator failure.</summary>
public sealed class EmulatorFailureTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-fail-" + Guid.NewGuid().ToString("N"));

    public EmulatorFailureTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private const string MameLog = """
        [INFO] Version: 1.22.2
        [ERROR] [Environ] GET_VARIABLE: mame2003-plus_nvram_bootstraps - Invalid value.
        [ERROR] [Environ] GET_VARIABLE: mame2003-plus_stv_bios - Invalid value.
        [WARN] [SDL] Couldn't open haptic device of the joypad #2: Haptic: SDL_SYS_HapticOpenFromJoystick failed..
        [libretro ERROR] [MAME 2003+] tes3verb.2l  NOT FOUND
        [libretro ERROR] [MAME 2003+] tes3verb.2j  NOT FOUND
        [libretro ERROR] [MAME 2003+] tes1verb.2k  NOT FOUND
        """;

    [Fact]
    public void Missing_mame_files_are_named_and_the_version_mismatch_is_explained()
    {
        FailureFinding finding = EmulatorFailure.Interpret("", MameLog);
        Assert.NotNull(finding.Reason);
        Assert.Contains("missing 3 files", finding.Reason);
        Assert.Contains("tes3verb.2l, tes3verb.2j, tes1verb.2k", finding.Reason);
        Assert.Contains("different version of MAME", finding.Reason);
        Assert.Equal("", finding.Output);   // the reason already says it
    }

    [Theory]
    [InlineData("[libretro ERROR] [Opera]: no BIOS ROM found")]
    [InlineData("[libretro ERROR] BIOS file bios_CD_U.bin not found")]
    [InlineData("[libretro ERROR] Missing BIOS: scph5501.bin")]
    [InlineData("[ERROR] Sega CD BIOS required")]
    public void A_core_that_found_no_bios_says_to_add_the_firmware_to_romm(string line)
    {
        FailureFinding finding = EmulatorFailure.Interpret("", "[INFO] start\n" + line);
        Assert.Contains("Add it as firmware on this platform in your RomM server", finding.Reason);
        Assert.Equal(line, finding.Output);   // what the core said is still shown
    }

    [Fact]
    public void Ordinary_errors_are_not_mistaken_for_a_missing_bios()
    {
        Assert.Null(EmulatorFailure.Interpret("", "[libretro ERROR] [Opera]: failure opening image - x.m3u").Reason);
        Assert.Null(EmulatorFailure.Interpret("", "[INFO] BIOS loaded from system folder").Reason);
    }

    [Fact]
    public void A_long_list_of_missing_files_is_cut_short()
    {
        string log = string.Join("\n", Enumerable.Range(1, 9).Select(i => $"[libretro ERROR] [MAME 2003+] rom{i}.bin  NOT FOUND"));
        string reason = EmulatorFailure.MissingRomReason(log)!;
        Assert.Contains("missing 9 files", reason);
        Assert.Contains("rom6.bin and 3 more", reason);
        Assert.DoesNotContain("rom7.bin", reason);
        Assert.Contains("missing 1 file that", EmulatorFailure.MissingRomReason("[libretro ERROR] [MAME 2003+] a.bin  NOT FOUND")!);
        Assert.Null(EmulatorFailure.MissingRomReason("[INFO] nothing wrong"));
    }

    [Fact]
    public void Without_a_known_reason_the_error_lines_of_the_log_are_shown_and_the_noise_is_left_out()
    {
        const string log = """
            [INFO] [Core] Loading dynamic libretro core from: "x"
            [ERROR] [Environ] GET_VARIABLE: some_option - Invalid value.
            [libretro ERROR] Failed to load content: the disc image is damaged.
            [WARN] [SDL] Couldn't open haptic device of the joypad #2
            [INFO] all fine
            """;
        FailureFinding finding = EmulatorFailure.Interpret("", log);
        Assert.Null(finding.Reason);
        Assert.Equal("[libretro ERROR] Failed to load content: the disc image is damaged.", finding.Output);
    }

    [Fact]
    public void What_the_emulator_printed_itself_is_kept_instead_of_the_log()
    {
        FailureFinding finding = EmulatorFailure.Interpret("Could not open game.iso", "[libretro ERROR] something else failed");
        Assert.Equal("Could not open game.iso", finding.Output);
    }

    [Fact]
    public void Investigate_reads_only_logs_written_since_the_game_started()
    {
        string old = Path.Combine(_root, "old.log");
        File.WriteAllText(old, "[libretro ERROR] [MAME 2003+] stale.bin  NOT FOUND");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-2));
        string fresh = Path.Combine(_root, "retroarch-last.log");
        File.WriteAllText(fresh, "[libretro ERROR] [MAME 2003+] fresh.bin  NOT FOUND");

        FailureFinding finding = EmulatorFailure.Investigate(_root, DateTime.UtcNow.AddMinutes(-1), "");
        Assert.Contains("fresh.bin", finding.Reason);
        Assert.DoesNotContain("stale.bin", finding.Reason);
    }

    [Fact]
    public void Another_emulators_own_log_is_used_too()
    {
        File.WriteAllText(Path.Combine(_root, "dolphin.log"), "00:01 I[Core]: starting\n00:01 E[Boot]: Could not read the disc image\n");
        FailureFinding finding = EmulatorFailure.Investigate(_root, DateTime.UtcNow.AddMinutes(-1), "");
        Assert.Contains("Could not read the disc image", finding.Output);
    }

    [Fact]
    public void The_message_gives_the_reason_instead_of_the_list_of_likely_causes()
    {
        string message = EmulatorExit.Describe("RetroArch", 1, TimeSpan.FromSeconds(1), false, "", "The game's ROM set is missing 2 files.")!;
        Assert.Contains("RetroArch stopped with an error straight after starting (exit code 1).", message);
        Assert.Contains("The game's ROM set is missing 2 files.", message);
        Assert.DoesNotContain("It did not say why", message);
        Assert.DoesNotContain("Common causes", message);

        string plain = EmulatorExit.Describe("RetroArch", 1, TimeSpan.FromSeconds(1), false, "")!;
        Assert.Contains("It did not say why", plain);
        Assert.Contains("Common causes", plain);
    }

    [Fact]
    public void Retroarch_is_asked_for_a_small_log_of_its_own()
    {
        string install = Path.Combine(_root, "ra");
        LaunchContext ctx = new()
        {
            RomPath = Path.Combine(_root, "game.zip"), InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"),
            CorePath = Path.Combine(install, "cores", "mame2003_plus_libretro.dll"), PlatformSlug = "arcade", BiosFiles = [],
            Paths = new RommFrontend.Core.Storage.AppPaths(_root), Host = EmulatorHost.Windows,
        };
        EmulatorCatalog.RetroArch.Configure!(ctx);
        Assert.Contains("--verbose --log-file", EmulatorCatalog.RetroArch.BuildArguments(ctx));
        Assert.Contains("retroarch-last.log", EmulatorCatalog.RetroArch.BuildArguments(ctx));
        string cfg = File.ReadAllText(Path.Combine(install, "retroarch.cfg"));
        Assert.Contains("frontend_log_level = \"2\"", cfg);
        Assert.Contains("libretro_log_level = \"2\"", cfg);
    }
}
