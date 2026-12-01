using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for the licence setting Xenia needs for Xbox Live Arcade games.</summary>
public sealed class XeniaLicenseTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-license-" + Guid.NewGuid().ToString("N"));

    public XeniaLicenseTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private string Package(string name, uint contentType)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], contentType));
        return path;
    }

    private IniFile NewConfig() => new(Path.Combine(_root, "xenia-canary.config.toml"));

    [Fact]
    public void An_arcade_game_gets_license_mask_1_and_other_games_do_not()
    {
        IniFile arcade = NewConfig();
        XeniaLicense.Apply(arcade, Package("arcade", XeniaLicense.ArcadeContent));
        Assert.Equal("1", arcade.Get("Content", "license_mask"));

        IniFile dlc = NewConfig();
        XeniaLicense.Apply(dlc, Package("dlc", 2));
        Assert.Null(dlc.Get("Content", "license_mask"));

        IniFile missing = NewConfig();
        XeniaLicense.Apply(missing, Path.Combine(_root, "none.iso"));
        Assert.Null(missing.Get("Content", "license_mask"));
    }

    [Fact]
    public void A_disc_game_after_an_arcade_game_puts_license_mask_back_but_keeps_a_value_the_player_chose()
    {
        IniFile toml = NewConfig();
        toml.Set("Content", "license_mask", "1");
        XeniaLicense.Apply(toml, Path.Combine(_root, "none.iso"));
        Assert.Equal("0", toml.Get("Content", "license_mask"));

        toml.Set("Content", "license_mask", "-1");
        XeniaLicense.Apply(toml, Path.Combine(_root, "none.iso"));
        Assert.Equal("-1", toml.Get("Content", "license_mask"));
    }
}
