using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for audio and folder game.</summary>
public sealed class AudioAndFolderGameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-audio-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();
    private readonly AppPaths _paths;
    private readonly RommApiClient _client;

    public AudioAndFolderGameTests()
    {
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
        _client = new RommApiClient(_server.Url, "u", "p", false);
    }

    public void Dispose() { _client.Dispose(); _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    private async Task<RommRom> RoadRashFromSyncAsync()
    {
        LibrarySnapshot snap = await new LibraryService(_paths).SyncAsync(_client, null, default);
        return snap.Roms.Single(r => r.Id == 170);
    }

    [Fact]
    public async Task Sync_reads_the_file_list_of_folder_games_so_the_soundtrack_is_known()
    {
        RommRom rom = await RoadRashFromSyncAsync();
        Assert.True(rom.HasSoundtrack);
        Assert.Equal(2, rom.Files.Count);
        Assert.Equal(["Road Rash.mp3"], RomFiles.Soundtrack(rom).Select(f => f.FileName));

        // ...and it survives a restart, so the soundtrack is listed offline too.
        RommRom reloaded = new LibraryService(_paths).LoadCached()!.Roms.Single(r => r.Id == 170);
        Assert.Equal(2, reloaded.Files.Count);
    }

    [Fact]
    public async Task Folder_game_downloads_just_the_game_file_and_never_the_soundtrack()
    {
        RommRom rom = await RoadRashFromSyncAsync();
        CacheService cache = new(_paths, () => _client);

        string path = await cache.EnsureRomAsync(rom, null, default);

        Assert.EndsWith("Road Rash.SMD", path);                       // real extension, ready for an emulator
        Assert.Equal("SMDDATA", await File.ReadAllTextAsync(path));   // the game file itself, not a zip
        Assert.Equal(0, _server.WholeFolderRequests);                 // the 12 MB folder zip was never requested
        Assert.Equal(0, _server.SoundtrackRangeRequests);             // and the mp3 wasn't fetched either
        Assert.Empty(Directory.GetFiles(_paths.Audio, "*", SearchOption.AllDirectories));

        // Played again with no server at all: pure cache hit, same launch file.
        CacheService offline = new(_paths, () => null);
        Assert.Equal(path, await offline.EnsureRomAsync(rom, null, default));
    }

    [Fact]
    public async Task Folder_game_whose_file_list_is_unknown_fetches_it_before_downloading()
    {
        // Simulates an old snapshot: the list data says "nested folder" but no files were stored.
        RommRom rom = await RoadRashFromSyncAsync();
        rom.Files = new();
        CacheService cache = new(_paths, () => _client);

        string path = await cache.EnsureRomAsync(rom, null, default);

        Assert.EndsWith("Road Rash.SMD", path);
        Assert.Equal(0, _server.WholeFolderRequests);
    }

    [Fact]
    public async Task Soundtrack_can_be_cached_on_demand_and_reused()
    {
        RommRom rom = await RoadRashFromSyncAsync();
        RommRomFile track = RomFiles.Soundtrack(rom)[0];
        CacheService cache = new(_paths, () => _client);

        Assert.False(cache.IsAudioCached(rom, track));
        string path = await cache.EnsureAudioAsync(rom, track, null, default);

        Assert.True(cache.IsAudioCached(rom, track));
        Assert.Equal(FakeRommServer.SoundtrackBytes, await File.ReadAllBytesAsync(path));
        Assert.Equal(path, await new CacheService(_paths, () => null).EnsureAudioAsync(rom, track, null, default)); // offline reuse
    }
}
