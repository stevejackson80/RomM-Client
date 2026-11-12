using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;
using Xunit.Abstractions;

namespace RommFrontend.Tests;

/// <summary>Hits the real internet. Run with ROMM_NETWORK_TESTS=1.</summary>
public sealed class NetworkTests(ITestOutputHelper output)
{
    private static bool Enabled => Environment.GetEnvironmentVariable("ROMM_NETWORK_TESTS") == "1";

    /// <summary>
    /// Adds the GITHUB_TOKEN (when present, e.g. in Actions) to api.github.com requests only, to lift the anonymous
    /// rate limit. Other hosts (dolphin-emu.org, the libretro buildbot, release downloads) never see the token.
    /// </summary>
    private sealed class GitHubApiAuthHandler : DelegatingHandler
    {
        public GitHubApiAuthHandler() : base(new HttpClientHandler()) { }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
            if (!string.IsNullOrEmpty(token) && request.RequestUri?.Host == "api.github.com")
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            return base.SendAsync(request, ct);
        }
    }

    [Fact]
    public async Task Every_emulator_source_resolves_to_a_downloadable_url()
    {
        if (!Enabled) return;
        using var http = new HttpClient(new GitHubApiAuthHandler());
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend-tests/1.0");
        foreach (var e in EmulatorCatalog.All)
        {
            var (url, name) = await e.Source.ResolveAsync(http, default);
            using var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
            output.WriteLine($"{e.Id}: {name} -> {(int)head.StatusCode} {head.Content.Headers.ContentLength / 1048576} MB");
            Assert.True(head.IsSuccessStatusCode, $"{e.Id} {url}");
        }
    }

    [Fact]
    public async Task Every_retroarch_core_exists_on_the_buildbot()
    {
        if (!Enabled) return;
        using var http = new HttpClient();
        foreach (var core in PlatformCatalog.RetroArchCores.Values.Distinct())
        {
            using var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head,
                $"https://buildbot.libretro.com/nightly/windows/x86_64/latest/{core}.dll.zip"));
            output.WriteLine($"{core}: {(int)head.StatusCode}");
            Assert.True(head.IsSuccessStatusCode, core);
        }
    }

    [Fact]
    public async Task Every_retroarch_core_and_the_linux_package_exist_on_the_buildbot_for_linux()
    {
        if (!Enabled) return;
        using var http = new HttpClient();
        var urls = PlatformCatalog.RetroArchCores.Values.Distinct().Select(core => EmulatorManager.CoreDownloadUrl(EmulatorHost.Linux, core))
            .Append(((DirectUrl)EmulatorCatalog.RetroArch.SourceFor(EmulatorHost.Linux)).Url);
        foreach (var url in urls)
        {
            using var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
            output.WriteLine($"{url}: {(int)head.StatusCode}");
            Assert.True(head.IsSuccessStatusCode, url);
        }
    }

    [Fact]
    public async Task Every_standalone_linux_appimage_resolves_to_a_downloadable_url()
    {
        if (!Enabled) return;
        using var http = new HttpClient(new GitHubApiAuthHandler());
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend-tests/1.0");
        foreach (var e in EmulatorCatalog.Standalone.Where(e => e.Linux is not null))
        {
            var (url, name) = await e.SourceFor(EmulatorHost.Linux).ResolveAsync(http, default);
            using var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
            output.WriteLine($"{e.Id} (Linux): {name} -> {(int)head.StatusCode} {head.Content.Headers.ContentLength / 1048576} MB");
            Assert.True(head.IsSuccessStatusCode, $"{e.Id} {url}");
        }
    }

    [Theory]
    [InlineData("psx")]
    [InlineData("ngc")]
    [InlineData("snes")]
    public async Task Real_install_produces_a_launchable_exe(string platform)
    {
        if (!Enabled) return;
        var root = Path.Combine(Path.GetTempPath(), "romm-net-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(root); paths.EnsureCreated();
            var mgr = new EmulatorManager(paths, new AppSettings());
            var req = mgr.GetRequirement(platform)!;
            Assert.False(req.Installed);
            await mgr.InstallAsync(req, null, default);
            Assert.True(mgr.GetRequirement(platform)!.Installed);
            output.WriteLine(mgr.FindExe(req.Emulator));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
