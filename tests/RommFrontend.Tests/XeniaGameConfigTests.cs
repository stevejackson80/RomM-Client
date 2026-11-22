using System.IO.Compression;
using System.Text;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for Xenia game configuration.</summary>
public sealed class XeniaGameConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-xcfg-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static MemoryStream Repo(params (string path, string body)[] files)
    {
        MemoryStream ms = new();
        using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
                foreach ((string? path, string? body) in files)
                {
                    ZipArchiveEntry e = zip.CreateEntry(path);
                    using (StreamWriter w = new(e.Open(), new UTF8Encoding(false)))
                    {
                        w.Write(body);
                    }
                }
        }
        ms.Position = 0;
        return ms;
    }

    private static MemoryStream SampleRepo(string body = "[GPU]\nvsync = false\n") => Repo(
        ("optimized-settings-main/settings/5451083B.toml", body),
        ("optimized-settings-main/settings/4d5307e6.toml", "[GPU]\nfoo = 1\n"),       // lower-case id is normalised
        ("optimized-settings-main/README.md", "readme"),
        ("optimized-settings-main/assets/5451083B.png", "png"),
        ("optimized-settings-main/settings/../../evil.toml", "x"),
        ("optimized-settings-main/settings/not-an-id.toml", "x"));

    [Fact]
    public void Each_settings_file_becomes_that_games_xenia_config()
    {
        int n = XeniaGameConfigs.Extract(SampleRepo(), _dir);

        Assert.Equal(2, n);
        string text = File.ReadAllText(Path.Combine(_dir, "5451083B.config.toml"));
        Assert.StartsWith(XeniaGameConfigs.ManagedHeader, text);
        Assert.Contains("[GPU]", text);
        Assert.True(File.Exists(Path.Combine(_dir, "4D5307E6.config.toml")));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);   // nothing else, and nothing outside the folder
        Assert.False(File.Exists(Path.Combine(_dir, "..", "evil.toml")));
    }

    [Fact]
    public void Refreshing_updates_files_we_wrote_but_not_ones_the_player_edited()
    {
        XeniaGameConfigs.Extract(SampleRepo(), _dir);
        File.WriteAllText(Path.Combine(_dir, "4D5307E6.config.toml"), "[GPU]\nmy_tweak = true\n");   // no managed header: the player's own

        XeniaGameConfigs.Extract(SampleRepo("[GPU]\nvsync = true\n"), _dir);

        Assert.Contains("vsync = true", File.ReadAllText(Path.Combine(_dir, "5451083B.config.toml")));
        Assert.Equal("[GPU]\nmy_tweak = true\n", File.ReadAllText(Path.Combine(_dir, "4D5307E6.config.toml")));
    }

    [Fact]
    public async Task First_launch_downloads_then_waits_a_week_before_asking_again()
    {
        int calls = 0;
        Task<Stream> Open(CancellationToken _) { calls++; return Task.FromResult<Stream>(SampleRepo()); }
        DateTime t0 = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(2, await XeniaGameConfigs.EnsureAsync(_dir, default, Open, t0));
        Assert.Equal(0, await XeniaGameConfigs.EnsureAsync(_dir, default, Open, t0.AddDays(3)));     // still fresh
        Assert.Equal(1, calls);
        Assert.Equal(2, await XeniaGameConfigs.EnsureAsync(_dir, default, Open, t0.AddDays(8)));     // stale: refresh
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task No_internet_does_not_stop_the_game_and_is_retried_next_time()
    {
        int calls = 0;
        Task<Stream> Offline(CancellationToken _) { calls++; throw new HttpRequestException("offline"); }

        Assert.Equal(0, await XeniaGameConfigs.EnsureAsync(_dir, default, Offline));
        Assert.Equal(0, await XeniaGameConfigs.EnsureAsync(_dir, default, Offline));
        Assert.Equal(2, calls);   // no stamp was written, so each launch tries again
    }

    [Fact]
    public async Task A_garbled_download_is_ignored()
    {
        Task<Stream> Junk(CancellationToken _) => Task.FromResult<Stream>(new MemoryStream(Encoding.ASCII.GetBytes("<html>rate limited</html>")));
        Assert.Equal(0, await XeniaGameConfigs.EnsureAsync(_dir, default, Junk));
        Assert.True(XeniaGameConfigs.IsStale(_dir, DateTime.UtcNow));
    }

    [Fact]
    public void Xenia_fetches_the_settings_before_launching()
    {
        Assert.NotNull(EmulatorCatalog.ById("xenia")!.Prepare);
        Assert.Equal("https://github.com/xenia-manager/optimized-settings/archive/refs/heads/main.zip", XeniaGameConfigs.ArchiveUrl);
    }
}
