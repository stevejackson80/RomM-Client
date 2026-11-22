using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for deleted game cache.</summary>
public sealed class DeletedGameCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-del-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;
    private readonly CacheService _cache;

    public DeletedGameCacheTests()
    {
        _paths = new AppPaths(_root);
        _cache = new CacheService(_paths, () => null);
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Game(string platform, int id)
    {
        string dir = Path.Combine(_paths.Roms, platform, id.ToString());
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "game.bin"), "x");
        return dir;
    }

    [Fact]
    public void Games_the_server_no_longer_lists_are_removed_and_the_rest_kept()
    {
        string kept = Game("snes", 1);
        string gone = Game("snes", 2);
        string goneElsewhere = Game("ps3", 3);

        Assert.Equal(2, _cache.RemoveGamesNotIn([1]));

        Assert.True(Directory.Exists(kept));
        Assert.False(Directory.Exists(gone));
        Assert.False(Directory.Exists(goneElsewhere));
    }

    [Fact]
    public void An_empty_server_list_never_empties_the_cache()
    {
        string dir = Game("snes", 1);
        Assert.Equal(0, _cache.RemoveGamesNotIn([]));
        Assert.True(Directory.Exists(dir));
    }
}
