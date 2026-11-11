using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class AzaharTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-azahar-" + Guid.NewGuid().ToString("N"));

    public AzaharTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    /// <summary>A minimal .3ds: an NCSD header whose first partition is an NCCH with the given crypto flag byte.</summary>
    private string Rom(string name, bool encrypted)
    {
        var bytes = new byte[0x4200];
        "NCSD"u8.CopyTo(bytes.AsSpan(0x100));
        BitConverter.GetBytes(0x20u).CopyTo(bytes, 0x120);                 // partition 0 at 0x20 * 0x200 = 0x4000
        "NCCH"u8.CopyTo(bytes.AsSpan(0x4000 + 0x100));
        bytes[0x4000 + 0x188 + 7] = encrypted ? (byte)0x00 : (byte)0x04;   // bit 2 = "no crypto"
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact] public void A_retail_dump_is_recognised_as_encrypted() => Assert.True(N3dsRom.IsEncrypted(Rom("retail.3ds", encrypted: true)));
    [Fact] public void A_decrypted_dump_is_recognised_as_decrypted() => Assert.False(N3dsRom.IsEncrypted(Rom("clean.3ds", encrypted: false)));

    [Fact]
    public void Files_that_arent_3ds_games_are_left_alone()
    {
        var junk = Path.Combine(_root, "notes.3ds");
        File.WriteAllText(junk, "this is not a game");
        Assert.Null(N3dsRom.IsEncrypted(junk));
        Assert.Null(N3dsRom.IsEncrypted(Path.Combine(_root, "missing.3ds")));
        Assert.Null(N3dsRom.IsEncrypted(Path.Combine(_root, "game.cia")));     // other formats are not judged here
    }

    private LaunchContext Context(string rom, params string[] bios)
    {
        var install = Path.Combine(_root, "azahar");
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = rom, InstallDir = install, ExePath = Path.Combine(install, "azahar.exe"), PlatformSlug = "3ds",
            BiosFiles = bios, Paths = new AppPaths(Path.Combine(_root, "data")),
        };
    }

    private string Firmware(string name)
    {
        var path = Path.Combine(_root, "firmware", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "keys");
        return path;
    }

    [Fact]
    public void The_game_is_passed_last_because_azahar_ignores_it_anywhere_else()
    {
        var ctx = Context("C:\\g\\Mario.3ds");
        Assert.Equal("-f \"C:\\g\\Mario.3ds\"", EmulatorCatalog.ById("azahar")!.BuildArguments(ctx));
    }

    [Fact]
    public void An_encrypted_game_without_keys_explains_what_to_add_instead_of_failing_silently()
    {
        var ctx = Context(Rom("retail.3ds", true));
        var ex = Assert.Throws<InvalidOperationException>(() => EmulatorCatalog.ById("azahar")!.Configure!(ctx));
        Assert.Contains("aes_keys.txt", ex.Message);
        Assert.Contains("RomM", ex.Message);
    }

    [Fact]
    public void Keys_from_the_server_are_installed_and_let_an_encrypted_game_start()
    {
        var ctx = Context(Rom("retail.3ds", true), Firmware("aes_keys.txt"), Firmware("seeddb.bin"), Firmware("unrelated.bin"));

        EmulatorCatalog.ById("azahar")!.Configure!(ctx);

        var sysdata = Path.Combine(ctx.InstallDir, "user", "sysdata");
        Assert.True(File.Exists(Path.Combine(sysdata, "aes_keys.txt")));
        Assert.True(File.Exists(Path.Combine(sysdata, "seeddb.bin")));
        Assert.False(File.Exists(Path.Combine(sysdata, "unrelated.bin")));
    }

    [Fact]
    public void A_decrypted_game_needs_no_keys()
    {
        var ctx = Context(Rom("clean.3ds", false));
        EmulatorCatalog.ById("azahar")!.Configure!(ctx);   // no exception
        Assert.True(Directory.Exists(Path.Combine(ctx.InstallDir, "user", "sysdata")));
    }

    [Fact]
    public void Keys_already_installed_keep_working_when_the_server_is_unreachable()
    {
        var first = Context(Rom("retail.3ds", true), Firmware("aes_keys.txt"));
        EmulatorCatalog.ById("azahar")!.Configure!(first);

        var offline = Context(Rom("retail.3ds", true));               // no firmware list this time
        EmulatorCatalog.ById("azahar")!.Configure!(offline);          // still fine: the keys are already there
    }

    [Fact]
    public void Key_file_names_match_regardless_of_case()
    {
        var sysdata = Path.Combine(_root, "sysdata");
        AzaharKeys.Install([Firmware("AES_KEYS.TXT")], sysdata);
        Assert.True(AzaharKeys.HasKeys(sysdata));
    }
}
