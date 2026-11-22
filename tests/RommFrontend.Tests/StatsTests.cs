using RommFrontend.Core.Api;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class StatsFormatTests
{
    [Theory]
    [InlineData(0, "Not played")]
    [InlineData(20_000, "<1m")]
    [InlineData(45 * 60_000, "45m")]
    [InlineData(65 * 60_000, "1h 05m")]
    [InlineData(12 * 3_600_000L + 40 * 60_000, "12h")]
    public void Durations_read_naturally(long ms, string expected) => Assert.Equal(expected, StatsFormat.Duration(ms));

    [Fact]
    public void Last_played_reads_as_relative_time()
    {
        DateTimeOffset now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("Never", StatsFormat.Ago(null, now));
        Assert.Equal("Today", StatsFormat.Ago(now.AddMinutes(-30), now));
        Assert.Equal("Yesterday", StatsFormat.Ago(now.AddDays(-1), now));
        Assert.Equal("5 days ago", StatsFormat.Ago(now.AddDays(-5), now));
        Assert.Equal("3 weeks ago", StatsFormat.Ago(now.AddDays(-21), now));
    }

    [Theory]
    [InlineData("completed_100", "Completed 100%")]
    [InlineData("never_playing", "Never playing")]
    [InlineData(null, "Not set")]
    [InlineData("something_new", "Not set")]
    public void Statuses_have_friendly_names(string? status, string expected) => Assert.Equal(expected, RomStatus.Display(status));

    [Fact]
    public void Playtime_index_adds_up_sessions_per_game_and_ignores_unattributed_ones()
    {
        DateTime t = DateTime.UtcNow;
        Dictionary<int, PlayTimeStat> index = PlaytimeIndex.Build(
        [
            new PlaySessionRecord { RomId = 1, DurationMs = 1000, EndTime = t },
            new PlaySessionRecord { RomId = 1, DurationMs = 2000, EndTime = t.AddHours(1) },
            new PlaySessionRecord { RomId = null, DurationMs = 9999 },
            new PlaySessionRecord { RomId = 2, DurationMs = 0 },
        ]);
        Assert.Equal(3000, index[1].TotalMs);
        Assert.Equal(2, index[1].Sessions);
        Assert.Equal(t.AddHours(1), index[1].LastEnd);
        Assert.False(index.ContainsKey(2));
        Assert.Single(index);
    }
}

public sealed class StatsServerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-stats-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();
    private readonly AppPaths _paths;
    private readonly RommApiClient _client;

    public StatsServerTests()
    {
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
        _client = new RommApiClient(_server.Url, "u", "p", false);
    }

    public void Dispose() { _client.Dispose(); _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    private static readonly DateTime T0 = new(2026, 3, 1, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Sync_brings_in_your_record_and_total_playtime()
    {
        LibrarySnapshot snap = await new LibraryService(_paths).SyncAsync(_client, null, default);
        RommRom rom = snap.Roms.Single(r => r.Id == 170);

        Assert.Equal("incomplete", rom.RomUser!.Status);
        Assert.Equal(8, rom.RomUser.Rating);
        Assert.Equal(40, rom.RomUser.Completion);
        Assert.True(rom.RomUser.NowPlaying);
        Assert.Equal(2_700_000, snap.Playtime[170].TotalMs);   // 30 + 15 minutes
        Assert.False(snap.Playtime.ContainsKey(0));             // the unattributed session isn't shown against a game

        // Everything survives a restart, so it also shows offline.
        LibrarySnapshot reloaded = new LibraryService(_paths).LoadCached()!;
        Assert.Equal(8, reloaded.Roms.Single(r => r.Id == 170).RomUser!.Rating);
        Assert.Equal(2_700_000, reloaded.Playtime[170].TotalMs);
    }

    [Fact]
    public async Task A_server_without_stats_still_syncs_the_library()
    {
        _server.StatsUnavailable = true;
        LibrarySnapshot snap = await new LibraryService(_paths).SyncAsync(_client, null, default);
        Assert.NotEmpty(snap.Roms);
        Assert.Empty(snap.Playtime);
    }

    [Fact]
    public void Short_sessions_are_not_recorded()
    {
        StatsService stats = new(_paths.StatsOutboxFile, () => "dev");
        Assert.False(stats.Record(170, T0, T0.AddSeconds(3)));
        Assert.Equal(0, stats.PendingCount);
    }

    [Fact]
    public async Task A_finished_session_is_sent_once_and_counted_straight_away()
    {
        LibraryService lib = new(_paths);
        LibrarySnapshot snap = await lib.SyncAsync(_client, null, default);
        StatsService stats = new(_paths.StatsOutboxFile, () => "device-1");

        Assert.True(stats.Record(170, T0, T0.AddMinutes(20)));
        Assert.Equal(2_700_000 + 1_200_000, stats.TotalMs(snap, 170));   // pending time already shows

        Assert.Equal(1, await stats.FlushAsync(_client, default));
        Assert.Equal("device-1", _server.LastIngestDeviceId);
        Assert.Equal(0, stats.PendingCount);
        Assert.Contains(_server.Sessions, s => s.RomId == 170 && s.Start == T0 && s.Ms == 1_200_000);

        // After a refresh the server's total is the same number, with nothing double-counted.
        await lib.RefreshPlaytimeAsync(_client, default);
        Assert.Equal(3_900_000, stats.TotalMs(lib.Current, 170));
    }

    [Fact]
    public async Task Offline_sessions_wait_in_the_outbox_and_survive_a_restart()
    {
        StatsService stats = new(_paths.StatsOutboxFile, () => "d");
        stats.Record(170, T0, T0.AddMinutes(5));
        _server.StatsUnavailable = true;

        Assert.Equal(0, await stats.FlushAsync(_client, default));
        Assert.Equal(1, stats.PendingCount);

        StatsService restarted = new(_paths.StatsOutboxFile, () => "d");
        Assert.Equal(300_000, restarted.PendingMs(170));

        _server.StatsUnavailable = false;
        Assert.Equal(1, await restarted.FlushAsync(_client, default));
        Assert.Equal(0, restarted.PendingCount);
    }

    [Fact]
    public async Task Sending_the_same_session_twice_does_not_double_count()
    {
        StatsService stats = new(_paths.StatsOutboxFile, () => "d");
        stats.Record(170, T0, T0.AddMinutes(5));
        await stats.FlushAsync(_client, default);
        int before = _server.Sessions.Count;

        // e.g. the app closed before it could clear its outbox, so it sends the same session again
        StatsService again = new(_paths.StatsOutboxFile + ".2", () => "d");
        again.Record(170, T0, T0.AddMinutes(5));
        Assert.Equal(1, await again.FlushAsync(_client, default));   // the server says "already have it" and that's fine

        Assert.Equal(before, _server.Sessions.Count);
        Assert.Equal(0, again.PendingCount);
    }

    [Fact]
    public async Task Saving_progress_sends_the_whole_record_and_stores_the_answer()
    {
        LibraryService lib = new(_paths);
        await lib.SyncAsync(_client, null, default);

        RommRomUser? saved = await _client.UpdateRomPropsAsync(170, new RomUserWrite
        {
            Status = RomStatus.Finished, Completion = 100, Rating = 9, Difficulty = 4, NowPlaying = false, Backlogged = false,
        }, updateLastPlayed: false, default);
        await lib.ApplyRomUserAsync(170, saved!, default);

        Assert.Equal(170, _server.LastPropsRomId);
        Assert.DoesNotContain("update_last_played", _server.LastPropsQuery);
        Assert.Contains("\"status\":\"finished\"", _server.LastPropsBody);
        Assert.Contains("\"completion\":100", _server.LastPropsBody);

        RommRom rom = lib.Current!.Roms.Single(r => r.Id == 170);
        Assert.Equal("finished", rom.RomUser!.Status);
        Assert.Equal(9, rom.RomUser.Rating);
        Assert.Equal("finished", new LibraryService(_paths).LoadCached()!.Roms.Single(r => r.Id == 170).RomUser!.Status);
    }

    [Fact]
    public async Task Marking_a_game_as_played_asks_the_server_to_update_last_played()
    {
        await _client.UpdateRomPropsAsync(170, new RomUserWrite { NowPlaying = true, Status = RomStatus.Incomplete }, updateLastPlayed: true, default);
        Assert.Contains("update_last_played=true", _server.LastPropsQuery);
    }

    private static DeviceRegistration Me => DeviceRegistration.ForThisComputer("1.2.3");

    [Fact]
    public async Task First_run_registers_this_computer_and_keeps_the_servers_id()
    {
        string? id = await StatsService.EnsureDeviceAsync(_client, null, Me, default);

        Assert.Equal("dev-1", id);
        Assert.Contains($"\"name\":\"{Environment.MachineName}\"", _server.LastDeviceBody);
        Assert.Contains("\"client\":\"RomM Frontend\"", _server.LastDeviceBody);
        Assert.Contains("\"allow_existing\":true", _server.LastDeviceBody);   // never adds a duplicate of this computer
    }

    [Fact]
    public async Task A_known_device_is_reused_not_registered_again()
    {
        string? id = await StatsService.EnsureDeviceAsync(_client, null, Me, default);
        Assert.Equal(id, await StatsService.EnsureDeviceAsync(_client, id, Me, default));
        Assert.Equal(1, _server.DeviceRegistrations);
    }

    [Fact]
    public async Task A_device_the_server_no_longer_has_or_that_belongs_to_another_user_is_replaced()
    {
        // The saved id isn't one of this user's devices (deleted on the server, or issued under another login).
        string? id = await StatsService.EnsureDeviceAsync(_client, "someone-elses-device", Me, default);
        Assert.Equal("dev-1", id);
    }

    [Fact]
    public async Task When_the_server_cant_be_asked_the_saved_device_is_kept()
    {
        _client.Dispose();
        RommApiClient offline = new("http://127.0.0.1:9", "u", "p", false);
        Assert.Equal("saved", await StatsService.EnsureDeviceAsync(offline, "saved", Me, default));
        Assert.Null(await StatsService.EnsureDeviceAsync(offline, null, Me, default));
        offline.Dispose();
    }

    [Fact]
    public async Task Sessions_are_filed_under_the_registered_device()
    {
        string? id = await StatsService.EnsureDeviceAsync(_client, null, Me, default);
        StatsService stats = new(_paths.StatsOutboxFile, () => id);
        stats.Record(170, T0, T0.AddMinutes(5));
        await stats.FlushAsync(_client, default);
        Assert.Equal("dev-1", _server.LastIngestDeviceId);
    }

    [Fact]
    public async Task A_refused_save_is_reported_not_swallowed()
    {
        _server.StatsUnavailable = true;
        RommApiException ex = await Assert.ThrowsAsync<RommApiException>(() =>
            _client.UpdateRomPropsAsync(170, new RomUserWrite(), false, default));
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, ex.StatusCode);
    }
}
