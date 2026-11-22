using System.Security.Cryptography;
using System.Text;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for PS3 updates.</summary>
public sealed class Ps3UpdatesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-ps3upd-" + Guid.NewGuid().ToString("N"));

    public Ps3UpdatesTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private const string Wipeout = """
        <?xml version='1.0' encoding='UTF-8'?>
        <titlepatch status="alive" titleid="BCES00664"><tag name="BCES00664_T7" popup="true">
        <package version="02.51" size="7710704" sha1sum="a0be72390c1945e445bb87a5ce0fbee08fb7048b" url="http://b0.example/b.pkg" ps3_system_ver="04.0000"><paramsfo><TITLE>WipEout HD</TITLE></paramsfo></package>
        <package version="02.10" size="11391856" sha1sum="4da5a7abc0996bec3320cb08df48eeb25fadc5a4" url="http://b0.example/a.pkg" ps3_system_ver="02.5000"/>
        <package version="02.50" size="8692912" sha1sum="ccee085c50a1a5082fef8d49dc81e503d6d69ae5" url="http://b0.example/c.pkg" ps3_system_ver="04.0000"/>
        </tag></titlepatch>
        """;

    [Fact]
    public void Sonys_list_is_read_oldest_first()
    {
        List<Ps3Patch> patches = Ps3Updates.ParsePatches(Wipeout);
        Assert.Equal(["02.10", "02.50", "02.51"], patches.Select(p => p.Version));
        Assert.Equal(11391856, patches[0].Size);
        Assert.Equal("http://b0.example/a.pkg", patches[0].Url);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Not found")]
    [InlineData("<Error><Code>NoSuchKey</Code></Error>")]
    [InlineData("<titlepatch status=\"alive\" titleid=\"X\"></titlepatch>")]
    [InlineData("<titlepatch")]
    public void An_empty_or_unusable_answer_means_no_updates(string answer) => Assert.Empty(Ps3Updates.ParsePatches(answer));

    [Fact]
    public void Every_update_newer_than_the_installed_version_is_needed_in_order()
    {
        List<Ps3Patch> patches = Ps3Updates.ParsePatches(Wipeout);

        Ps3UpdateStatus fromDisc = new("BCES00664", "02.00", patches);
        Assert.Equal(["02.10", "02.50", "02.51"], fromDisc.Pending.Select(p => p.Version));
        Assert.True(fromDisc.UpdateAvailable);
        Assert.Equal(11391856 + 8692912 + 7710704, fromDisc.PendingBytes);

        Ps3UpdateStatus partway = new("BCES00664", "02.50", patches);
        Assert.Equal(["02.51"], partway.Pending.Select(p => p.Version));

        Ps3UpdateStatus current = new("BCES00664", "02.51", patches);
        Assert.False(current.UpdateAvailable);
        Assert.Equal("02.51", current.Latest!.Version);
    }

    [Fact]
    public void With_no_known_version_everything_is_needed() =>
        Assert.Equal(3, new Ps3UpdateStatus("BCES00664", null, Ps3Updates.ParsePatches(Wipeout)).Pending.Count);

    [Fact]
    public void Versions_compare_as_numbers_not_text()
    {
        Assert.True(Ps3Updates.VersionNumber("01.05") < Ps3Updates.VersionNumber("02.00"));
        Assert.True(Ps3Updates.VersionNumber("02.50") < Ps3Updates.VersionNumber("02.51"));
        Assert.True(Ps3Updates.VersionNumber("09.99") < Ps3Updates.VersionNumber("10.00"));  
        Assert.Equal(0, Ps3Updates.VersionNumber(null));
    }

    private static void WriteSfo(string path, string version)
    {
        byte[] keys = Encoding.ASCII.GetBytes("APP_VER\0");
        byte[] value = Encoding.ASCII.GetBytes(version + "\0");
        byte[] data = new byte[36 + keys.Length + value.Length];
        Encoding.ASCII.GetBytes("\0PSF").CopyTo(data, 0);
        BitConverter.GetBytes(36u).CopyTo(data, 8);
        BitConverter.GetBytes((uint)(36 + keys.Length)).CopyTo(data, 12);
        BitConverter.GetBytes(1u).CopyTo(data, 16);
        BitConverter.GetBytes((uint)value.Length).CopyTo(data, 24);
        BitConverter.GetBytes((uint)value.Length).CopyTo(data, 28);
        keys.CopyTo(data, 36);
        value.CopyTo(data, 36 + keys.Length);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
    }

    [Fact]
    public void The_installed_version_is_the_newer_of_the_disc_and_an_installed_update()
    {
        Assert.Equal("02.00", Ps3Updates.InstalledVersion(_dir, "BCES00664", "02.00"));   // nothing installed yet

        WriteSfo(Path.Combine(_dir, "dev_hdd0", "game", "BCES00664", "PARAM.SFO"), "02.51");
        Assert.Equal("02.51", Ps3Updates.InstalledVersion(_dir, "BCES00664", "02.00"));
        Assert.Equal("02.51", Ps3Updates.InstalledVersion(_dir, "BCES00664", null));
        Assert.Equal("02.60", Ps3Updates.InstalledVersion(_dir, "BCES00664", "02.60"));   // a newer disc wins
    }

    private string MakePkg(out string sha1)
    {
        byte[] body = new byte[5000];
        new Random(7).NextBytes(body);
        byte[] trailer = new byte[0x20];
        new Random(9).NextBytes(trailer);
        sha1 = Convert.ToHexString(SHA1.HashData(body)).ToLowerInvariant();
        string file = Path.Combine(_dir, "u.pkg");
        File.WriteAllBytes(file, [.. body, .. trailer]);
        return file;
    }

    [Fact]
    public void A_complete_download_matches_sonys_checksum_which_ignores_the_trailer()
    {
        string file = MakePkg(out string? sha1);
        Assert.True(Ps3Updates.IsIntact(file, sha1));
        Assert.True(Ps3Updates.IsIntact(file, sha1.ToUpperInvariant()));
    }

    [Fact]
    public void A_damaged_or_short_download_does_not_match()
    {
        string file = MakePkg(out string? sha1);
        byte[] bytes = File.ReadAllBytes(file);
        bytes[100] ^= 0xFF;
        File.WriteAllBytes(file, bytes);
        Assert.False(Ps3Updates.IsIntact(file, sha1));

        File.WriteAllBytes(file, new byte[10]);
        Assert.False(Ps3Updates.IsIntact(file, sha1));
    }
}
