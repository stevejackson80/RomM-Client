using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class PlatformStyleTests
{
    [Theory]
    [InlineData("nes", "#E5484D")]
    [InlineData("gba", "#6A5ACD")]
    [InlineData("genesis-slash-megadrive", "#3B82F6")] // alias resolves to genesis
    [InlineData("GBA", "#6A5ACD")]                      // case-insensitive
    public void Known_platforms_have_their_signature_colour(string slug, string expected) =>
        Assert.Equal(expected, PlatformStyle.AccentHex(slug));

    [Fact]
    public void Unknown_platform_falls_back_to_the_manufacturer_colour() =>
        Assert.Equal("#E5484D", PlatformStyle.AccentHex("some-new-nintendo-thing", "Nintendo"));

    [Theory]
    [InlineData("zx-spectrum")]
    [InlineData("amiga")]
    [InlineData("")]
    public void Unknown_platform_gets_a_valid_stable_colour(string slug)
    {
        string a = PlatformStyle.AccentHex(slug);
        Assert.Matches("^#[0-9A-F]{6}$", a);
        Assert.Equal(a, PlatformStyle.AccentHex(slug));
    }

    [Fact]
    public void Different_unknown_platforms_get_different_colours() =>
        Assert.NotEqual(PlatformStyle.AccentHex("amiga"), PlatformStyle.AccentHex("zx-spectrum"));
}

public sealed class PlayHistoryTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "romm-hist-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() { try { File.Delete(_file); } catch { } }

    [Fact]
    public void Most_recent_comes_first_and_replaying_moves_a_game_to_the_front()
    {
        PlayHistory h = new(_file);
        DateTimeOffset t = DateTimeOffset.UtcNow;
        h.Record(1, t); h.Record(2, t.AddMinutes(1)); h.Record(3, t.AddMinutes(2));
        Assert.Equal([3, 2, 1], h.Recent(10).Select(e => e.RomId));

        h.Record(1, t.AddMinutes(3));
        Assert.Equal([1, 3, 2], h.Recent(10).Select(e => e.RomId));
        Assert.Equal(2, h.Recent(1)[0].Count); // played twice
    }

    [Fact]
    public void History_survives_a_restart_and_is_capped()
    {
        PlayHistory h = new(_file);
        DateTimeOffset t = DateTimeOffset.UtcNow;
        for (int i = 0; i < 100; i++) h.Record(i, t.AddSeconds(i));
        PlayHistory reloaded = new(_file);
        Assert.Equal(60, reloaded.Recent(500).Count);
        Assert.Equal(99, reloaded.Recent(1)[0].RomId);
    }

    [Fact]
    public void Corrupt_history_file_is_ignored()
    {
        File.WriteAllText(_file, "{ not json");
        Assert.Empty(new PlayHistory(_file).Recent(5));
    }

    [Fact]
    public void Forget_removes_a_game()
    {
        PlayHistory h = new(_file);
        h.Record(5); h.Record(6);
        h.Forget(5);
        Assert.Equal([6], h.Recent(5).Select(e => e.RomId));
    }
}
