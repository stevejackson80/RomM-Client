using System.Diagnostics;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for Azahar saves.</summary>
public sealed class AzaharSavesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-azsave-" + Guid.NewGuid().ToString("N"));

    public AzaharSavesTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private const ulong TitleId = 0x000400000007AF00UL;

    /// <summary>A minimal .3ds whose partition 0 header carries a title id.</summary>
    private string Rom(string name = "game.3ds")
    {
        byte[] bytes = new byte[0x4200];
        "NCSD"u8.CopyTo(bytes.AsSpan(0x100));
        BitConverter.GetBytes(0x20u).CopyTo(bytes, 0x120);
        "NCCH"u8.CopyTo(bytes.AsSpan(0x4000 + 0x100));
        BitConverter.GetBytes(TitleId).CopyTo(bytes, 0x4000 + 0x118);
        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private LaunchContext Context(string rom)
    {
        string install = Path.Combine(_root, "azahar");
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = rom, InstallDir = install, ExePath = Path.Combine(install, "azahar.exe"), PlatformSlug = "3ds",
            BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")), RomId = 114,
        };
    }

    [Fact] public void The_title_id_is_read_from_the_game_file() => Assert.Equal(TitleId, N3dsRom.ProgramId(Rom()));

    [Fact]
    public void Files_that_arent_games_have_no_title_id()
    {
        string junk = Path.Combine(_root, "x.3ds");
        File.WriteAllText(junk, "not a game");
        Assert.Null(N3dsRom.ProgramId(junk));
        Assert.Null(N3dsRom.ProgramId(Path.Combine(_root, "game.cia")));
    }

    [Fact]
    public void Saves_are_found_by_title_id_inside_azahars_folders_and_no_state_is_synced()
    {
        LaunchContext ctx = Context(Rom());
        IReadOnlyList<SaveItem> items = EmulatorCatalog.ById("azahar")!.SaveItems!(ctx);

        SaveItem save = items.Single(i => i.Slot == "autosave");
        SaveItem ext = items.Single(i => i.Slot == "extdata");
        string zero = new('0', 32);
        Assert.Equal(Path.Combine(ctx.InstallDir, "user", "sdmc", "Nintendo 3DS", zero, zero, "title", "00040000", "0007af00", "data"), save.LocalPath);
        Assert.Equal(Path.Combine(ctx.InstallDir, "user", "sdmc", "Nintendo 3DS", zero, zero, "extdata", "00000000", "000007AF"), ext.LocalPath);
        Assert.DoesNotContain(items, i => i.Kind == SaveKind.State);   // Azahar's developers say states must not replace in-game saves
        Assert.Equal(2, items.Count);
        Assert.True(save.IsFolder && ext.IsFolder);
        Assert.All(items, i => Assert.Equal("azahar", i.Emulator));
    }

    [Fact]
    public void A_game_azahar_cant_identify_has_nothing_to_sync()
    {
        string junk = Path.Combine(_root, "x.cia");
        File.WriteAllText(junk, "x");
        Assert.Empty(EmulatorCatalog.ById("azahar")!.SaveItems!(Context(junk)));
    }

    [Fact]
    public void Keys_are_never_sent_unless_the_emulators_own_window_has_the_focus()
    {
        // The test host has no window in front.
        using (Process me = Process.GetCurrentProcess())
        {
            Assert.False(WindowKeys.SendChord(me, WindowKeys.Ctrl, WindowKeys.Shift, WindowKeys.F(5)));
        }
    }
}
