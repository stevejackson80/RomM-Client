using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

public sealed class CemuKeysTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-cemukeys-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Server(string text)
    {
        Directory.CreateDirectory(_root);
        string f = Path.Combine(_root, "keys.txt");
        File.WriteAllText(f, text);
        return f;
    }

    [Fact]
    public void The_servers_keys_replace_Cemus_example_file()
    {
        string portable = Path.Combine(_root, "cemu", "portable");
        Directory.CreateDirectory(portable);
        File.WriteAllText(Path.Combine(portable, "keys.txt"), "# example\n");

        CemuSetup.InstallKeys([Server("# real\nabc # Common\n")], portable);

        Assert.Equal("# real\nabc # Common\n", File.ReadAllText(Path.Combine(portable, "keys.txt")));
    }

    [Fact]
    public void Nothing_happens_without_a_keys_file_on_the_server()
    {
        string portable = Path.Combine(_root, "cemu", "portable");
        CemuSetup.InstallKeys([], portable);
        CemuSetup.InstallKeys([Path.Combine(_root, "other.bin")], portable);
        Assert.False(File.Exists(Path.Combine(portable, "keys.txt")));
    }

    [Fact]
    public void The_Wii_U_launch_installs_them()
    {
        EmulatorManager manager = new(new RommFrontend.Core.Storage.AppPaths(_root), new RommFrontend.Core.Storage.AppSettings(), EmulatorHost.Windows);
        EmulatorRequirement req = manager.GetRequirement("wiiu")!;
        string exe = Path.Combine(_root, "emulators", "cemu", "Cemu.exe");
        LaunchContext ctx = manager.BuildContext(req, exe, Path.Combine(_root, "Game.wua"), [Server("# real\n")], 1);

        EmulatorCatalog.ById("cemu")!.Configure!(ctx);

        Assert.Equal("# real\n", File.ReadAllText(Path.Combine(_root, "emulators", "cemu", "portable", "keys.txt")));
    }
}

public sealed class CemuDiscordTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-cemudisc-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public void Cemus_own_Discord_presence_is_off_in_a_new_file_and_switched_off_in_an_old_one()
    {
        CemuSetup.EnsureSettings(_root);
        Assert.Equal("false", System.Xml.Linq.XDocument.Load(CemuSetup.SettingsFile(_root)).Root!.Element("use_discord_presence")!.Value);

        File.WriteAllText(CemuSetup.SettingsFile(_root), "<content><use_discord_presence>true</use_discord_presence></content>");
        CemuSetup.EnsureSettings(_root);
        Assert.Equal("false", System.Xml.Linq.XDocument.Load(CemuSetup.SettingsFile(_root)).Root!.Element("use_discord_presence")!.Value);
    }
}
