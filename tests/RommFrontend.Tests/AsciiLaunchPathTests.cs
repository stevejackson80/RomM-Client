using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for ASCII launch path.</summary>
public sealed class AsciiLaunchPathTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-ascii-" + Guid.NewGuid().ToString("N"));

    public AsciiLaunchPathTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Theory]
    [InlineData("Pokémon Emerald Version.gba", "Pokemon Emerald Version.gba")]
    [InlineData("Sonic the Hedgehog.md", "Sonic the Hedgehog.md")]
    [InlineData("Pokémon™ Crystal.gbc", "Pokemon_ Crystal.gbc")]            // a symbol with no plain equivalent becomes "_"
    [InlineData("Ōkami (Disc 1).iso", "Okami (Disc 1).iso")]
    [InlineData("ドラゴンクエスト.nes", "________.nes")]
    public void Names_are_reduced_to_plain_ASCII_keeping_the_extension(string name, string expected) =>
        Assert.Equal(expected, AsciiLaunchPath.AsciiName(name));

    [WindowsFact]
    public void A_plain_path_is_handed_over_untouched()
    {
        string file = Path.Combine(_dir, "Plain Game.gba");
        File.WriteAllText(file, "rom");
        Assert.Equal(file, AsciiLaunchPath.Resolve(file));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [WindowsFact]
    public void An_accented_file_gets_a_plain_alias_beside_it_with_the_same_content()
    {
        string file = Path.Combine(_dir, "Pokémon Emerald Version.gba");
        File.WriteAllText(file, "emerald");

        string launch = AsciiLaunchPath.Resolve(file);

        Assert.Equal(Path.Combine(_dir, "Pokemon Emerald Version.gba"), launch);
        Assert.True(AsciiLaunchPath.IsAscii(launch));
        Assert.Equal("emerald", File.ReadAllText(launch));
        Assert.Equal("emerald", File.ReadAllText(file));            // the real file is untouched
    }

    [WindowsFact]
    public void Launching_twice_reuses_the_alias()
    {
        string file = Path.Combine(_dir, "Pokémon.gba");
        File.WriteAllText(file, "x");

        string a = AsciiLaunchPath.Resolve(file);
        string b = AsciiLaunchPath.Resolve(file);

        Assert.Equal(a, b);
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [WindowsFact]
    public void A_stale_alias_of_a_different_file_is_replaced()
    {
        string file = Path.Combine(_dir, "Pokémon.gba");
        File.WriteAllText(file, "new version");
        File.WriteAllText(Path.Combine(_dir, "Pokemon.gba"), "old");

        Assert.Equal("new version", File.ReadAllText(AsciiLaunchPath.Resolve(file)));
    }

    [WindowsFact]
    public void A_cue_sheet_alias_still_finds_the_tracks_beside_it()
    {
        File.WriteAllText(Path.Combine(_dir, "Track 01.bin"), "data");
        string cue = Path.Combine(_dir, "Pokémon Stadium.cue");
        File.WriteAllText(cue, "FILE \"Track 01.bin\" BINARY");

        string launch = AsciiLaunchPath.Resolve(cue);

        Assert.Equal(_dir, Path.GetDirectoryName(launch));          // same folder, so the relative track name still resolves
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(launch)!, "Track 01.bin")));
    }
}
