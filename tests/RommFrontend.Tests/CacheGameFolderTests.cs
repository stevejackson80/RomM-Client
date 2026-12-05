using RommFrontend.Core.Api;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests that the cache finds the game folder a file is in, as it lays the folders out.</summary>
public sealed class CacheGameFolderTests : IDisposable
{
    // A dotted folder above the cache, as on Linux (~/.local/share), so a check that mistakes "." folders for ".." would show.
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-gamedir-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;

    public CacheGameFolderTests() => _paths = new AppPaths(Path.Combine(_root, ".local", "data"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Theory]
    [InlineData("Dungeon Keeper.zip", true)]
    [InlineData("content/Games/DOS/Dungeon Keeper.zip", true)]   // deep in a folder download, written with "/"
    [InlineData("content/Games/../Dungeon Keeper.zip", true)]    // a ".." that stays inside the game
    [InlineData("", false)]                                        // the game folder itself
    [InlineData("..", false)]                                      // the platform's folder
    [InlineData("../../../elsewhere/dos/314/Dungeon Keeper.zip", false)]   // outside the cache
    public void The_cache_says_which_game_folder_a_file_is_in(string inGame, bool found)
    {
        // The game folder as the cache itself makes it, so a change to its layout fails here.
        string gameDir = new CacheService(_paths, () => null).RomDirectory(new RommRom { Id = 314, PlatformSlug = "dos" });
        Assert.Equal(found ? gameDir : null, CacheService.RomDirectoryOf(Path.Combine(gameDir, inGame), _paths.Roms));
    }
}
