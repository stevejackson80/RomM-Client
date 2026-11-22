using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for Cemu Discord.</summary>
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
