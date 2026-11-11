using System.Net;
using RommFrontend.Core.Api;
using RommFrontend.Core.Audio;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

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
        var snap = await new LibraryService(_paths).SyncAsync(_client, null, default);
        return snap.Roms.Single(r => r.Id == 170);
    }

    [Fact]
    public async Task Sync_reads_the_file_list_of_folder_games_so_the_soundtrack_is_known()
    {
        var rom = await RoadRashFromSyncAsync();
        Assert.True(rom.HasSoundtrack);
        Assert.Equal(2, rom.Files.Count);
        Assert.Equal(["Road Rash.mp3"], RomFiles.Soundtrack(rom).Select(f => f.FileName));

        // ...and it survives a restart, so the soundtrack is listed offline too.
        var reloaded = new LibraryService(_paths).LoadCached()!.Roms.Single(r => r.Id == 170);
        Assert.Equal(2, reloaded.Files.Count);
    }

    [Fact]
    public async Task Folder_game_downloads_just_the_game_file_and_never_the_soundtrack()
    {
        var rom = await RoadRashFromSyncAsync();
        var cache = new CacheService(_paths, () => _client);

        var path = await cache.EnsureRomAsync(rom, null, default);

        Assert.EndsWith("Road Rash.SMD", path);                       // real extension, ready for an emulator
        Assert.Equal("SMDDATA", await File.ReadAllTextAsync(path));   // the game file itself, not a zip
        Assert.Equal(0, _server.WholeFolderRequests);                 // the 12 MB folder zip was never requested
        Assert.Equal(0, _server.SoundtrackRangeRequests);             // and the mp3 wasn't fetched either
        Assert.Empty(Directory.GetFiles(_paths.Audio, "*", SearchOption.AllDirectories));

        // Played again with no server at all: pure cache hit, same launch file.
        var offline = new CacheService(_paths, () => null);
        Assert.Equal(path, await offline.EnsureRomAsync(rom, null, default));
    }

    [Fact]
    public async Task Folder_game_whose_file_list_is_unknown_fetches_it_before_downloading()
    {
        // Simulates an old snapshot: the list data says "nested folder" but no files were stored.
        var rom = await RoadRashFromSyncAsync();
        rom.Files = new();
        var cache = new CacheService(_paths, () => _client);

        var path = await cache.EnsureRomAsync(rom, null, default);

        Assert.EndsWith("Road Rash.SMD", path);
        Assert.Equal(0, _server.WholeFolderRequests);
    }

    [Fact]
    public async Task Soundtrack_can_be_cached_on_demand_and_reused()
    {
        var rom = await RoadRashFromSyncAsync();
        var track = RomFiles.Soundtrack(rom)[0];
        var cache = new CacheService(_paths, () => _client);

        Assert.False(cache.IsAudioCached(rom, track));
        var path = await cache.EnsureAudioAsync(rom, track, null, default);

        Assert.True(cache.IsAudioCached(rom, track));
        Assert.Equal(FakeRommServer.SoundtrackBytes, await File.ReadAllBytesAsync(path));
        Assert.Equal(path, await new CacheService(_paths, () => null).EnsureAudioAsync(rom, track, null, default)); // offline reuse
    }

    // ---------------- streaming proxy ----------------

    private async Task<(LocalStreamProxy proxy, Uri url)> ProxyForSoundtrackAsync()
    {
        var rom = await RoadRashFromSyncAsync();
        var track = RomFiles.Soundtrack(rom)[0];
        var cache = new CacheService(_paths, () => _client);
        var proxy = new LocalStreamProxy(() => _client);
        return (proxy, proxy.Register(cache.AudioServerPath(rom, track), track.FileName));
    }

    [Fact]
    public async Task Proxy_streams_a_byte_range_so_seeking_works_without_downloading_the_file()
    {
        var (proxy, url) = await ProxyForSoundtrackAsync();
        using var _ = proxy;
        using var http = new HttpClient();

        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Range", "bytes=10-19");
        using var resp = await http.SendAsync(req);

        Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
        Assert.Equal("audio/mpeg", resp.Content.Headers.ContentType!.MediaType);          // the server says octet-stream
        Assert.Equal("bytes 10-19/1000", resp.Content.Headers.ContentRange!.ToString());
        Assert.Equal(FakeRommServer.SoundtrackBytes[10..20], await resp.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Proxy_adds_the_login_so_the_player_does_not_need_credentials()
    {
        var (proxy, url) = await ProxyForSoundtrackAsync();
        using var _ = proxy;
        using var http = new HttpClient(); // no Authorization header at all

        var all = await http.GetByteArrayAsync(url);

        Assert.Equal(FakeRommServer.SoundtrackBytes, all);
    }

    [Fact]
    public async Task Proxy_answers_head_requests_with_the_length_but_no_body()
    {
        var (proxy, url) = await ProxyForSoundtrackAsync();
        using var _ = proxy;
        using var http = new HttpClient();

        using var resp = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal(1000, resp.Content.Headers.ContentLength);
    }

    [Fact]
    public async Task Proxy_refuses_unknown_tokens_and_non_read_methods()
    {
        var (proxy, url) = await ProxyForSoundtrackAsync();
        using var _ = proxy;
        using var http = new HttpClient();

        var wrongToken = new Uri($"http://127.0.0.1:{proxy.Port}/s/{new string('0', 32)}/x.mp3");
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(wrongToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"http://127.0.0.1:{proxy.Port}/api/platforms")).StatusCode); // not a way to reach the server
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await http.PostAsync(url, new StringContent("x"))).StatusCode);
    }

    [Fact]
    public async Task Proxy_only_listens_on_loopback()
    {
        var (proxy, url) = await ProxyForSoundtrackAsync();
        using var _ = proxy;
        Assert.Equal("127.0.0.1", url.Host);
    }

    [Theory]
    [InlineData("a.mp3", "audio/mpeg")]
    [InlineData("A.FLAC", "audio/flac")]
    [InlineData("x.ogg", "audio/ogg")]
    [InlineData("x.m4a", "audio/mp4")]
    public void Audio_content_types_come_from_the_extension(string name, string expected) =>
        Assert.Equal(expected, LocalStreamProxy.ContentTypeFor(Uri.EscapeDataString(name), "application/octet-stream"));
}
