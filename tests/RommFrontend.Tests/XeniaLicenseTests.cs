using System.IO.Compression;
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
    public void An_unpacked_arcade_game_is_found_by_its_folder_or_by_a_file_in_it()
    {
        string arcade = Path.Combine(_root, "Castlevania HD", "content");
        Directory.CreateDirectory(arcade);
        File.WriteAllText(Path.Combine(arcade, "default.xex"), "XEX2");
        File.WriteAllText(Path.Combine(arcade, "arcadeinfo.XML"), "<ArcadeInfo />");
        Assert.True(XeniaLicense.IsArcadeGame(arcade));
        Assert.True(XeniaLicense.IsArcadeGame(Path.Combine(arcade, "default.xex")));

        string disc = Path.Combine(_root, "Disc Game");
        Directory.CreateDirectory(disc);
        File.WriteAllText(Path.Combine(disc, "default.xex"), "XEX2");
        Assert.False(XeniaLicense.IsArcadeGame(disc));
        Assert.False(XeniaLicense.IsArcadeGame(Path.Combine(disc, "default.xex")));
    }

    [Fact]
    public void A_ZIP_of_an_arcade_game_is_found_by_its_ArcadeInfo_file_or_its_package_and_a_ZIP_of_a_disc_game_is_not()
    {
        string unpacked = Path.Combine(_root, "unpacked.zip");
        using (ZipArchive zip = ZipFile.Open(unpacked, ZipArchiveMode.Create))
        {
            zip.CreateEntry("default.xex");
            zip.CreateEntry("Game/ArcadeInfo.xml");
        }
        Assert.True(XeniaLicense.IsArcadeGame(unpacked));

        string packaged = Path.Combine(_root, "packaged.zip");
        using (ZipArchive zip = ZipFile.Open(packaged, ZipArchiveMode.Create))
        {
            using (Stream s = zip.CreateEntry("ABCDEF").Open())
            {
                s.Write(StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], XeniaLicense.ArcadeContent));
            }
        }
        Assert.True(XeniaLicense.IsArcadeGame(packaged));

        string dlc = Path.Combine(_root, "dlc.zip");
        using (ZipArchive zip = ZipFile.Open(dlc, ZipArchiveMode.Create))
        {
            using (Stream s = zip.CreateEntry("ABCDEF").Open())
            {
                s.Write(StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], 2));
            }
        }
        Assert.False(XeniaLicense.IsArcadeGame(dlc));
    }

    [Fact]
    public void Every_arcade_game_gets_1_even_over_an_older_value()
    {
        string pinball = Path.Combine(_root, "pinball");
        File.WriteAllBytes(pinball, StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], XeniaLicense.ArcadeContent, titleId: 0x58410A23));
        IniFile toml = NewConfig();
        toml.Set("Content", "license_mask", "-1");   // left by an earlier try
        XeniaLicense.Apply(toml, pinball);
        Assert.Equal("1", toml.Get("Content", "license_mask"));

        toml.Set("Content", "license_mask", "0");
        XeniaLicense.Apply(toml, Package("other", XeniaLicense.ArcadeContent));
        Assert.Equal("1", toml.Get("Content", "license_mask"));
    }

    [Fact]
    public void A_game_that_is_not_an_arcade_game_leaves_whatever_the_player_set()
    {
        IniFile toml = NewConfig();
        foreach (string value in new[] { "0", "1", "3", "-1" })
        {
            toml.Set("Content", "license_mask", value);
            XeniaLicense.Apply(toml, Path.Combine(_root, "none.iso"));
            Assert.Equal(value, toml.Get("Content", "license_mask"));
        }
    }

    [Fact]
    public void The_title_ID_is_read_from_a_package_and_is_unknown_for_a_missing_file()
    {
        string package = Path.Combine(_root, "pinball");
        File.WriteAllBytes(package, StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], XeniaLicense.ArcadeContent, titleId: 0x58410A23));
        Assert.Equal(0x58410A23u, XeniaLicense.TitleIdOf(package));
        Assert.Null(XeniaLicense.TitleIdOf(Path.Combine(_root, "missing")));
    }
}
