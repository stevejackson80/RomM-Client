using System.Xml.Linq;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for Cemu saves.</summary>
public sealed class CemuSavesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-cemu-" + Guid.NewGuid().ToString("N"));

    public CemuSavesTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(int romId = 12, EmulatorHost? host = null)
    {
        string install = Path.Combine(_root, "emulators", "cemu");
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = Path.Combine(_root, "Game.wua"), InstallDir = install, ExePath = Path.Combine(install, "Cemu.exe"), PlatformSlug = "wiiu",
            RomId = romId, BiosFiles = [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows,
        };
    }

    /// <summary>The layout Cemu really creates (seen on a fresh install): portable/mlc01/usr/save/&lt;kind&gt;/&lt;title&gt;/...</summary>
    private static string Mlc(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "portable", "mlc01", "usr", "save");

    private static void WriteSave(LaunchContext ctx, string kind, string title, string relative, string text, DateTime? when = null)
    {
        string path = Path.Combine(Mlc(ctx), kind, title, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        if (when is { } w) File.SetLastWriteTime(path, w);
    }

    private static string Store(LaunchContext ctx) => Path.Combine(ctx.Paths.Root, "saves", "cemu", ctx.RomId.ToString(), "WiiUSave");

    [Fact]
    public void Cemu_has_its_wii_u_saves_synced_as_one_folder_per_game()
    {
        LaunchContext ctx = Context();
        EmulatorDefinition cemu = EmulatorCatalog.ById("cemu")!;
        Assert.NotNull(cemu.RestoreSaves);
        Assert.NotNull(cemu.CaptureSaves);
        Assert.NotNull(cemu.ClearSaves);

        SaveItem item = Assert.Single(cemu.SaveItems!(ctx));
        Assert.True(item.IsFolder);
        Assert.Equal(SaveKind.Save, item.Kind);
        Assert.Equal("cemu", item.Emulator);
        Assert.Equal(Store(ctx), item.LocalPath);
        Assert.Equal("WiiUSave.zip", item.ServerFileName);
        Assert.EndsWith(Path.Combine("saves", "cemu", "12", "WiiUSave"), item.LocalPath);
    }

    [Fact]
    public void Resume_is_still_not_offered_for_cemu_since_it_has_no_save_states()
    {
        Assert.False(EmulatorCatalog.ById("cemu")!.ResumeOn(EmulatorHost.Windows).Available);
    }

    [Fact]
    public void After_a_game_closes_only_the_game_saves_it_wrote_are_kept_and_the_system_folders_are_left_out()
    {
        LaunchContext ctx = Context();
        DateTime started = DateTime.Now;
        WriteSave(ctx, "00050000", "101c9400", Path.Combine("user", "80000001", "game_data.sav"), "progress");   // this game, changed
        WriteSave(ctx, "00050000", "101c9400", Path.Combine("meta", "saveinfo.xml"), "<info/>");
        WriteSave(ctx, "00050000", "10176900", Path.Combine("user", "80000001", "old.sav"), "old", when: started.AddHours(-5));   // another title, untouched
        WriteSave(ctx, "00050010", "1004a000", "x.dat", "system");                                                // Cemu's own system save, changed

        CemuSaves.Capture(ctx, started);

        string store = Store(ctx);
        Assert.Equal("progress", File.ReadAllText(Path.Combine(store, "101c9400", "user", "80000001", "game_data.sav")));
        Assert.True(File.Exists(Path.Combine(store, "101c9400", "meta", "saveinfo.xml")));
        Assert.False(Directory.Exists(Path.Combine(store, "10176900")));            // untouched this session: not this game's
        Assert.False(Directory.Exists(Path.Combine(store, "1004a000")));            // a system save is never taken
        Assert.Equal(["101c9400"], Directory.GetDirectories(store).Select(Path.GetFileName));
    }

    [Fact]
    public void Synced_saves_are_put_back_where_cemu_looks_and_other_titles_are_left_alone()
    {
        LaunchContext ctx = Context();
        string store = Path.Combine(Store(ctx), "101c9400", "user", "80000001");
        Directory.CreateDirectory(store);
        File.WriteAllText(Path.Combine(store, "game_data.sav"), "from the server");
        WriteSave(ctx, "00050000", "101c9400", Path.Combine("user", "80000001", "game_data.sav"), "stale local copy");
        WriteSave(ctx, "00050000", "10176900", Path.Combine("user", "80000001", "other.sav"), "another game");

        CemuSaves.Restore(ctx);

        Assert.Equal("from the server", File.ReadAllText(Path.Combine(Mlc(ctx), "00050000", "101c9400", "user", "80000001", "game_data.sav")));
        Assert.Equal("another game", File.ReadAllText(Path.Combine(Mlc(ctx), "00050000", "10176900", "user", "80000001", "other.sav")));
    }

    [Fact]
    public void Restoring_into_a_fresh_install_creates_the_folders_it_needs()
    {
        LaunchContext ctx = Context();
        string store = Path.Combine(Store(ctx), "101c9400", "user", "80000001");
        Directory.CreateDirectory(store);
        File.WriteAllText(Path.Combine(store, "game_data.sav"), "x");
        Assert.False(Directory.Exists(Mlc(ctx)));            // Cemu has not run yet

        CemuSaves.Restore(ctx);

        Assert.True(File.Exists(Path.Combine(Mlc(ctx), "00050000", "101c9400", "user", "80000001", "game_data.sav")));
    }

    [Fact]
    public void Starting_fresh_removes_only_the_folders_this_games_store_holds()
    {
        LaunchContext ctx = Context();
        Directory.CreateDirectory(Path.Combine(Store(ctx), "101c9400", "user"));
        File.WriteAllText(Path.Combine(Store(ctx), "101c9400", "user", "a.sav"), "x");
        WriteSave(ctx, "00050000", "101c9400", Path.Combine("user", "a.sav"), "x");
        WriteSave(ctx, "00050000", "10176900", Path.Combine("user", "b.sav"), "keep me");

        CemuSaves.Clear(ctx);

        Assert.False(Directory.Exists(Path.Combine(Mlc(ctx), "00050000", "101c9400")));
        Assert.True(File.Exists(Path.Combine(Mlc(ctx), "00050000", "10176900", "user", "b.sav")));
    }

    [Fact]
    public void With_nothing_written_there_is_nothing_to_capture_or_restore()
    {
        LaunchContext ctx = Context();
        CemuSaves.Capture(ctx, DateTime.Now);       // Cemu has not created its storage
        CemuSaves.Restore(ctx);
        CemuSaves.Clear(ctx);
        Assert.False(Directory.Exists(Store(ctx)));
    }

    [Fact]
    public void Each_game_keeps_its_own_store_so_two_games_cannot_mix_their_saves()
    {
        LaunchContext a = Context(romId: 1);
        LaunchContext b = Context(romId: 2);
        DateTime started = DateTime.Now;
        WriteSave(a, "00050000", "aaaa0001", "user/s.sav", "game A");
        CemuSaves.Capture(a, started);

        // the next session is a different game that writes a different title
        Directory.Delete(Path.Combine(Mlc(b), "00050000", "aaaa0001"), true);
        WriteSave(b, "00050000", "bbbb0002", "user/s.sav", "game B");
        CemuSaves.Capture(b, started);

        Assert.Equal(["aaaa0001"], Directory.GetDirectories(Store(a)).Select(Path.GetFileName));
        Assert.Equal(["bbbb0002"], Directory.GetDirectories(Store(b)).Select(Path.GetFileName));
    }

    [Fact]
    public void The_same_paths_apply_on_linux_where_the_app_points_cemus_folders_at_portable()
    {
        LaunchContext linux = Context(host: EmulatorHost.Linux);
        Assert.Equal(Path.Combine(linux.InstallDir, "portable", "mlc01", "usr", "save", "00050000"), CemuSaves.SaveRoot(linux));
        // and the Linux build really does keep its data in "portable"
        Assert.Contains(EmulatorCatalog.ById("cemu")!.Linux!.DataLinks!, l => l.Target == "portable");
    }

    // ------------------------------------------------------------------ the first start

    [Fact]
    public void Cemu_gets_a_settings_file_before_its_first_start_so_it_never_shows_its_getting_started_window()
    {
        LaunchContext ctx = Context();
        string settings = CemuSetup.SettingsFile(Path.Combine(ctx.InstallDir, "portable"));
        Assert.False(File.Exists(settings));

        EmulatorCatalog.ById("cemu")!.Configure!(ctx);

        Assert.True(File.Exists(settings));
        XDocument xml = System.Xml.Linq.XDocument.Load(settings);                         // valid XML in the shape Cemu writes itself
        Assert.Equal("content", xml.Root!.Name.LocalName);
        Assert.Equal("false", xml.Root.Element("check_update")!.Value);
    }

    [Fact]
    public void An_existing_settings_file_keeps_everything_but_a_missing_sound_device()
    {
        LaunchContext ctx = Context();
        string portable = Path.Combine(ctx.InstallDir, "portable");
        Directory.CreateDirectory(portable);
        File.WriteAllText(CemuSetup.SettingsFile(portable), "<content><check_update>true</check_update><language>1</language></content>");

        EmulatorCatalog.ById("cemu")!.Configure!(ctx);
        EmulatorCatalog.ById("cemu")!.Configure!(ctx);

        XElement root = System.Xml.Linq.XDocument.Load(CemuSetup.SettingsFile(portable)).Root!;
        Assert.Equal("true", root.Element("check_update")!.Value);   // the player's own settings stay
        Assert.Equal("1", root.Element("language")!.Value);
        Assert.Equal("default", root.Element("Audio")!.Element("TVDevice")!.Value);
    }
}
