using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator saves.</summary>
public sealed class EmulatorSavesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-emusaves-" + Guid.NewGuid().ToString("N"));

    public EmulatorSavesTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string name, string rom, int romId = 5, string? install = null)
    {
        string dir = install ?? Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        return new LaunchContext
        {
            RomPath = rom, InstallDir = dir, ExePath = Path.Combine(dir, name + ".exe"), PlatformSlug = "x", BiosFiles = [],
            Paths = new AppPaths(Path.Combine(_root, "data")), RomId = romId, PlayerName = "ijacks",
        };
    }

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Theory]
    [InlineData("Final Fantasy VII (Disc 1)", "Final Fantasy VII (Disc 1)")]
    [InlineData("Alien: Resurrection", "Alien_ Resurrection")]
    [InlineData("What?/Why*", "What__Why_")]
    public void File_names_are_made_safe_for_windows(string name, string expected) => Assert.Equal(expected, EmulatorSaves.SafeFileName(name));

    // ---------------- DuckStation ----------------

    [Fact]
    public void DuckStation_gets_one_memory_card_per_game_named_after_the_game_file()
    {
        LaunchContext ctx = Context("duckstation", Path.Combine(Path.GetTempPath(), "Crash Bandicoot.chd"));
        IReadOnlyList<SaveItem> items = EmulatorCatalog.ById("duckstation")!.SaveItems!(ctx);

        SaveItem card = items.Single(i => i.Kind == SaveKind.Save);
        Assert.Equal(Path.Combine(ctx.InstallDir, "memcards", "Crash Bandicoot_1.mcd"), card.LocalPath);
        Assert.Equal("duckstation", card.Emulator);
        Assert.Equal(SaveKind.State, items.Single(i => i.Kind == SaveKind.State).Kind);
    }

    [Fact]
    public void DuckStation_is_configured_for_per_game_cards_and_resume_states()
    {
        LaunchContext ctx = Context("duckstation", "C:\\cache\\Crash.chd");
        EmulatorCatalog.ById("duckstation")!.Configure!(ctx);

        string ini = File.ReadAllText(Path.Combine(ctx.InstallDir, "settings.ini"));
        Assert.Contains("Card1Type = PerGameFileTitle", ini);
        Assert.Contains("SaveStateOnExit = true", ini);
    }

    [Fact]
    public void DuckStation_resumes_from_the_synced_state_only_when_there_is_one()
    {
        EmulatorDefinition ds = EmulatorCatalog.ById("duckstation")!;
        LaunchContext ctx = Context("duckstation", "C:\\cache\\Crash.chd");
        Assert.Equal("-batch -fullscreen -- \"C:\\cache\\Crash.chd\"", ds.BuildArguments(ctx));

        Write(EmulatorSaves.DuckStationResume(ctx), "state");
        Assert.Equal($"-batch -fullscreen -statefile \"{EmulatorSaves.DuckStationResume(ctx)}\" -- \"C:\\cache\\Crash.chd\"", ds.BuildArguments(ctx));
    }

    [Fact]
    public void DuckStation_keeps_only_the_resume_state_written_during_this_session()
    {
        EmulatorDefinition ds = EmulatorCatalog.ById("duckstation")!;
        LaunchContext ctx = Context("duckstation", "C:\\cache\\Crash.chd");
        string states = Path.Combine(ctx.InstallDir, "savestates");
        Write(Path.Combine(states, "SCUS-94900_resume.sav"), "old game's");
        File.SetLastWriteTime(Path.Combine(states, "SCUS-94900_resume.sav"), DateTime.Now.AddDays(-3));

        DateTime started = DateTime.Now.AddMinutes(-20);
        Write(Path.Combine(states, "SCUS-94426_resume.sav"), "this session");

        ds.CaptureSaves!(ctx, started);

        Assert.Equal("this session", File.ReadAllText(EmulatorSaves.DuckStationResume(ctx)));
    }

    [Fact]
    public void Nothing_is_captured_when_no_state_was_written()
    {
        LaunchContext ctx = Context("duckstation", "C:\\cache\\Crash.chd");
        EmulatorCatalog.ById("duckstation")!.CaptureSaves!(ctx, DateTime.Now);
        Assert.False(File.Exists(EmulatorSaves.DuckStationResume(ctx)));
    }

    // ---------------- PCSX2 ----------------

    [Fact]
    public async Task Pcsx2_gets_a_memory_card_of_its_own_per_game()
    {
        LaunchContext ctx = Context("pcsx2", "C:\\cache\\GTA.iso", romId: 42);
        await EmulatorCatalog.ById("pcsx2")!.Prepare!(ctx, default);

        string ini = File.ReadAllText(Path.Combine(ctx.InstallDir, "inis", "PCSX2.ini"));
        Assert.Contains("Slot1_Filename = romm-42.ps2", ini);
        Assert.Contains("SaveStateOnShutdown = true", ini);
        Assert.Contains("ConfirmShutdown = false", ini);
        SaveItem card = EmulatorCatalog.ById("pcsx2")!.SaveItems!(ctx).Single(i => i.Kind == SaveKind.Save);
        Assert.Equal(Path.Combine(ctx.InstallDir, "memcards", "romm-42.ps2"), card.LocalPath);
    }

    [Fact]
    public void Pcsx2_captures_its_resume_state()
    {
        LaunchContext ctx = Context("pcsx2", "C:\\cache\\GTA.iso");
        Write(Path.Combine(ctx.InstallDir, "sstates", "SLUS-20062 (A1B2C3D4).resume.p2s"), "ps2 state");
        Write(Path.Combine(ctx.InstallDir, "sstates", "SLUS-20062 (A1B2C3D4).01.p2s"), "a manual slot");

        EmulatorCatalog.ById("pcsx2")!.CaptureSaves!(ctx, DateTime.Now.AddMinutes(-5));

        Assert.Equal("ps2 state", File.ReadAllText(EmulatorSaves.Pcsx2Resume(ctx)));
    }

    // ---------------- PPSSPP ----------------

    [Fact]
    public void Ppsspp_save_folders_written_this_session_are_collected_for_this_game_only()
    {
        LaunchContext ctx = Context("ppsspp", "C:\\cache\\Crisis Core.iso");
        string saveData = Path.Combine(ctx.InstallDir, "memstick", "PSP", "SAVEDATA");
        Write(Path.Combine(saveData, "ULUS10336_OTHERGAME", "DATA.BIN"), "someone else's save");
        foreach (string f in Directory.GetFiles(saveData, "*", SearchOption.AllDirectories)) File.SetLastWriteTime(f, DateTime.Now.AddDays(-9));
        DateTime started = DateTime.Now.AddMinutes(-30);
        Write(Path.Combine(saveData, "ULUS10336_CRISIS", "DATA.BIN"), "crisis core save");
        Write(Path.Combine(saveData, "ULUS10336_CRISIS", "PARAM.SFO"), "params");

        EmulatorDefinition ppsspp = EmulatorCatalog.ById("ppsspp")!;
        ppsspp.CaptureSaves!(ctx, started);

        SaveItem item = ppsspp.SaveItems!(ctx).Single();
        Assert.True(item.IsFolder);
        Assert.Equal(["ULUS10336_CRISIS"], Directory.GetDirectories(item.LocalPath).Select(Path.GetFileName));
        Assert.Equal("crisis core save", File.ReadAllText(Path.Combine(item.LocalPath, "ULUS10336_CRISIS", "DATA.BIN")));
    }

    [Fact]
    public void Ppsspp_saves_from_the_server_are_put_back_where_the_emulator_looks()
    {
        LaunchContext ctx = Context("ppsspp", "C:\\cache\\Crisis Core.iso");
        string store = EmulatorCatalog.ById("ppsspp")!.SaveItems!(ctx).Single().LocalPath;
        Write(Path.Combine(store, "ULUS10336_CRISIS", "DATA.BIN"), "from the server");
        string target = Path.Combine(ctx.InstallDir, "memstick", "PSP", "SAVEDATA", "ULUS10336_CRISIS");
        Write(Path.Combine(target, "DATA.BIN"), "stale");
        Write(Path.Combine(target, "OLD.BIN"), "leftover");

        EmulatorCatalog.ById("ppsspp")!.RestoreSaves!(ctx);

        Assert.Equal("from the server", File.ReadAllText(Path.Combine(target, "DATA.BIN")));
        Assert.False(File.Exists(Path.Combine(target, "OLD.BIN")));
    }

    // ---------------- melonDS ----------------

    [Fact]
    public void MelonDs_battery_save_sits_beside_the_game_file()
    {
        LaunchContext ctx = Context("melonds", "C:\\cache\\nds\\12\\Pokemon Black.nds");
        Assert.Equal("C:\\cache\\nds\\12\\Pokemon Black.sav", EmulatorCatalog.ById("melonds")!.SaveItems!(ctx).Single().LocalPath);
    }

    // ---------------- xemu ----------------

    [Fact]
    public void Each_xbox_game_gets_its_own_disk_so_its_saves_are_a_single_file()
    {
        LaunchContext a = Context("xemu", "C:\\g\\Halo.iso", romId: 1);
        LaunchContext b = Context("xemu", "C:\\g\\Fable.iso", romId: 2, install: a.InstallDir);
        Assert.NotEqual(EmulatorSaves.XemuDisk(a), EmulatorSaves.XemuDisk(b));
        Assert.Equal(EmulatorSaves.XemuDisk(a), EmulatorCatalog.ById("xemu")!.SaveItems!(a).Single().LocalPath);
    }

    // ---------------- Xenia ----------------

    private static void XeniaProfileAndSave(string content, string xuid, string title, string saveContent)
    {
        Write(XeniaProfile.AccountPath(content, xuid), "account");
        Write(Path.Combine(content, xuid, title, "00000001", "profile.sav", "profile.save"), saveContent);
        Write(Path.Combine(content, xuid, title, "Headers", "00000001", "profile.sav.header"), "header");
        Write(Path.Combine(content, xuid, title, "000B0000", "downloaded-dlc.bin"), "big dlc");      // not the player's own save
        Write(Path.Combine(content, xuid, "FFFE07D1", "00010000", xuid, "4D5307D1.gpd"), "achievements");
    }

    [Fact]
    public void Xenia_saves_are_collected_by_game_without_the_profile_id_and_without_dlc()
    {
        LaunchContext ctx = Context("xenia", "C:\\g\\PGR3.iso");
        string content = Path.Combine(ctx.InstallDir, "content");
        XeniaProfileAndSave(content, "E030000054C71E9C", "4D5307D1", "career progress");

        EmulatorCatalog.ById("xenia")!.CaptureSaves!(ctx, DateTime.Now.AddMinutes(-10));

        string store = EmulatorCatalog.ById("xenia")!.SaveItems!(ctx).Single().LocalPath;
        Assert.Equal("career progress", File.ReadAllText(Path.Combine(store, "4D5307D1", "00000001", "profile.sav", "profile.save")));
        Assert.True(File.Exists(Path.Combine(store, "4D5307D1", "Headers", "00000001", "profile.sav.header")));
        Assert.False(Directory.Exists(Path.Combine(store, "4D5307D1", "000B0000")));     // DLC stays out of the sync
        Assert.False(Directory.Exists(Path.Combine(store, "FFFE07D1")));                  // so does the profile itself
        Assert.DoesNotContain("E030000054C71E9C", string.Join('|', Directory.GetFileSystemEntries(store, "*", SearchOption.AllDirectories)));
    }

    [Fact]
    public void Xenia_saves_from_another_computer_land_under_this_computers_profile()
    {
        LaunchContext other = Context("xenia", "C:\\g\\PGR3.iso");
        XeniaProfileAndSave(Path.Combine(other.InstallDir, "content"), "E030000054C71E9C", "4D5307D1", "career progress");
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;
        xenia.CaptureSaves!(other, DateTime.Now.AddMinutes(-10));
        string store = xenia.SaveItems!(other).Single().LocalPath;

        // A second computer: its own install and its own (different) offline profile, but the same synced store.
        LaunchContext second = Context("xenia2", "C:\\g\\PGR3.iso");
        string content = Path.Combine(second.InstallDir, "content");
        Write(XeniaProfile.AccountPath(content, "E0300000AAAA0001"), "account");

        xenia.RestoreSaves!(second);

        Assert.Equal("career progress", File.ReadAllText(Path.Combine(content, "E0300000AAAA0001", "4D5307D1", "00000001", "profile.sav", "profile.save")));
        Assert.True(Directory.Exists(store));
    }

    [Fact]
    public void Xenia_only_collects_a_game_that_was_actually_played()
    {
        LaunchContext ctx = Context("xenia", "C:\\g\\PGR3.iso");
        string content = Path.Combine(ctx.InstallDir, "content");
        XeniaProfileAndSave(content, "E030000054C71E9C", "4D5307D1", "old");
        foreach (string f in Directory.GetFiles(content, "*", SearchOption.AllDirectories)) File.SetLastWriteTime(f, DateTime.Now.AddDays(-5));

        EmulatorCatalog.ById("xenia")!.CaptureSaves!(ctx, DateTime.Now.AddMinutes(-10));

        Assert.False(Directory.Exists(EmulatorCatalog.ById("xenia")!.SaveItems!(ctx).Single().LocalPath));
    }

    [Fact]
    public void Start_fresh_clears_the_games_saves_from_the_emulators_own_folders()
    {
        LaunchContext ctx = Context("ppsspp", "C:\\cache\\Crisis Core.iso");
        SaveItem item = EmulatorCatalog.ById("ppsspp")!.SaveItems!(ctx).Single();
        Write(Path.Combine(item.LocalPath, "ULUS10336_CRISIS", "DATA.BIN"), "synced");
        string mine = Path.Combine(ctx.InstallDir, "memstick", "PSP", "SAVEDATA", "ULUS10336_CRISIS");
        string other = Path.Combine(ctx.InstallDir, "memstick", "PSP", "SAVEDATA", "ULES00000_OTHER");
        Write(Path.Combine(mine, "DATA.BIN"), "local");
        Write(Path.Combine(other, "DATA.BIN"), "another game");

        EmulatorCatalog.ById("ppsspp")!.ClearSaves!(ctx);

        Assert.False(Directory.Exists(mine));
        Assert.True(Directory.Exists(other));      // other games' saves are never touched
    }

    [Fact]
    public void Start_fresh_clears_xenia_saves_for_the_game_but_not_the_profile()
    {
        LaunchContext ctx = Context("xenia", "C:\\g\\PGR3.iso");
        string content = Path.Combine(ctx.InstallDir, "content");
        XeniaProfileAndSave(content, "E030000054C71E9C", "4D5307D1", "career");
        EmulatorCatalog.ById("xenia")!.CaptureSaves!(ctx, DateTime.Now.AddMinutes(-10));

        EmulatorCatalog.ById("xenia")!.ClearSaves!(ctx);

        Assert.False(Directory.Exists(Path.Combine(content, "E030000054C71E9C", "4D5307D1", "00000001")));
        Assert.True(File.Exists(XeniaProfile.AccountPath(content, "E030000054C71E9C")));
    }
}
