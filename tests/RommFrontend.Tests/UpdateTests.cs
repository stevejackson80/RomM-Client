using System.Text;
using RommFrontend.Core.Storage;
using RommFrontend.Core.Updates;

namespace RommFrontend.Tests;

/// <summary>Tests for finding, downloading and installing a new version of the app.</summary>
public sealed class UpdateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-update-" + Guid.NewGuid().ToString("N"));
    public UpdateTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // ------------------------------------------------------------------ versions

    [Theory]
    [InlineData("0.4.0", "0.3.0", true)]
    [InlineData("v0.3.1", "0.3.0", true)]
    [InlineData("1.0.0", "0.9.9", true)]
    [InlineData("0.10.0", "0.9.0", true)]        // numbers, not text
    [InlineData("0.3.0", "0.3.0", false)]
    [InlineData("0.2.9", "0.3.0", false)]
    [InlineData("1.0.0", "1.0.0-beta.1", true)]   // a release is newer than its own pre-release
    [InlineData("1.0.0-beta.2", "1.0.0-beta.1", true)]
    [InlineData("1.0.0-beta.10", "1.0.0-beta.9", true)]
    [InlineData("1.0.0-beta", "1.0.0", false)]
    public void Versions_are_compared_the_way_semantic_versions_are(string a, string b, bool aIsNewer)
    {
        Assert.Equal(aIsNewer, AppVersion.Parse(a)! > AppVersion.Parse(b)!);
    }

    [Fact]
    public void The_build_suffix_and_a_missing_patch_number_are_understood_and_rubbish_is_not_a_version()
    {
        Assert.Equal("0.3.0", AppVersion.Parse("0.3.0+abc123def")!.ToString());
        Assert.Equal("1.2.0", AppVersion.Parse("1.2")!.ToString());
        Assert.Null(AppVersion.Parse("latest"));
        Assert.Null(AppVersion.Parse(""));
        Assert.Null(AppVersion.Parse(null));
    }

    [Fact]
    public void This_build_knows_its_own_version()
    {
        Assert.NotNull(AppVersion.Parse(UpdateService.CurrentVersion));
    }

    // ------------------------------------------------------------------ choosing a release

    private static string Release(string tag, bool draft = false, bool pre = true, params string[] assets) =>
        $$"""
        {"tag_name":"{{tag}}","name":"RomM Client {{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(pre ? "true" : "false")}},
         "published_at":"2026-11-13T10:00:00Z","body":"## What's new\n- a thing",
         "assets":[{{string.Join(",", assets.Select(a => $$"""{"name":"{{a}}","size":1048576,"browser_download_url":"{{Downloads}}{{tag}}/{{a}}"}"""))}}]}
        """;

    /// <summary>Where this repository's release files are downloaded from.</summary>
    private const string Downloads = "https://github.com/stevejackson80/RomM-Client/releases/download/";

    [Theory]
    [InlineData("https://example.test/")]
    [InlineData("http://github.com/stevejackson80/RomM-Client/releases/download/")]                    // not encrypted
    [InlineData("https://github.com/someone-else/RomM-Client/releases/download/")]
    [InlineData("https://github.com.example.test/stevejackson80/RomM-Client/releases/download/")]
    [InlineData("https://github.com@example.test/stevejackson80/RomM-Client/releases/download/")]
    public void A_release_whose_files_are_not_this_repositorys_downloads_is_not_offered(string elsewhere)
    {
        string good = Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe", "SHA256SUMS.txt"]);
        string newer = Release("v0.5.0", assets: ["RommClient-Setup-0.5.0.exe", "SHA256SUMS.txt"]);

        // Either address pointing elsewhere is enough: the installer's, or the checksums'.
        foreach (string file in new[] { "v0.5.0/RommClient-Setup-0.5.0.exe", "v0.5.0/SHA256SUMS.txt" })
        {
            string json = Feed(newer.Replace(Downloads + file, elsewhere + file), good);
            Assert.Equal("0.4.0", UpdateService.Newest(json, "0.3.0", false)!.Version);
        }
    }

    [Theory]
    [InlineData("v0.5.0/../../../../../someone-else/x/")]          // starts with the right text, ends somewhere else
    [InlineData("v0.5.0/%2e%2e/%2e%2e/%2e%2e/%2e%2e/%2e%2e/someone-else/x/")]
    [InlineData("v0.5.0/../v0.4.0/")]
    public void An_address_that_climbs_out_of_its_release_is_not_taken(string path)
    {
        string good = Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe", "SHA256SUMS.txt"]);
        string newer = Release("v0.5.0", assets: ["RommClient-Setup-0.5.0.exe", "SHA256SUMS.txt"])
            .Replace(Downloads + "v0.5.0/RommClient", Downloads + path + "RommClient");

        Assert.Equal("0.4.0", UpdateService.Newest(Feed(newer, good), "0.3.0", false)!.Version);
    }

    [Fact]
    public void A_tag_that_is_more_than_a_plain_version_name_is_not_offered()
    {
        // The tag becomes part of the address a file must have, so it may not carry separators of its own.
        string odd = Release("v0.5.0+a/b", assets: ["RommClient-Setup-0.5.0.exe", "SHA256SUMS.txt"]);

        Assert.Null(UpdateService.Newest(Feed(odd), "0.3.0", false));
    }

    [Theory]
    [InlineData("v0.5.0/other.exe")]                                   // another file of the same release
    [InlineData("v0.5.0/..%2Fv0.4.0%2FRommClient-Setup-0.5.0.exe")]    // separators .NET leaves encoded
    [InlineData("v0.5.0/RommClient-Setup-0.5.0.exe?x=1")]
    public void An_address_that_is_not_exactly_the_files_own_is_not_taken(string path)
    {
        string good = Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe", "SHA256SUMS.txt"]);
        string newer = Release("v0.5.0", assets: ["RommClient-Setup-0.5.0.exe", "SHA256SUMS.txt"])
            .Replace(Downloads + "v0.5.0/RommClient-Setup-0.5.0.exe", Downloads + path);

        Assert.Equal("0.4.0", UpdateService.Newest(Feed(newer, good), "0.3.0", false)!.Version);
    }

    [Fact]
    public void A_release_that_points_at_another_releases_files_is_not_offered()
    {
        // Otherwise a changed list could present an old build as a new version.
        string old = Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe", "SHA256SUMS.txt"]);
        string dressedUp = old.Replace("\"tag_name\":\"v0.4.0\"", "\"tag_name\":\"v9.9.9\"");

        Assert.Equal("0.4.0", UpdateService.Newest(Feed(dressedUp, old), "0.3.0", false)!.Version);
    }

    private static string Feed(params string[] releases) => "[" + string.Join(",", releases) + "]";

    [Fact]
    public void The_newest_release_with_a_package_for_this_system_is_offered()
    {
        string json = Feed(
            Release("v0.5.0", assets: ["RommClient-Setup-0.5.0.exe", "RomM-Client-0.5.0-x86_64.AppImage", "SHA256SUMS.txt"]),
            Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe", "RomM-Client-0.4.0-x86_64.AppImage", "SHA256SUMS.txt"]),
            Release("v0.3.0", assets: ["RommClient-Setup-0.3.0.exe", "SHA256SUMS.txt"]));

        UpdateInfo win = UpdateService.Newest(json, "0.3.0", linux: false)!;
        Assert.Equal("0.5.0", win.Version);
        Assert.Equal("RommClient-Setup-0.5.0.exe", win.AssetName);
        Assert.Equal(Downloads + "v0.5.0/RommClient-Setup-0.5.0.exe", win.AssetUrl);
        Assert.Equal(Downloads + "v0.5.0/SHA256SUMS.txt", win.ChecksumsUrl);
        Assert.True(win.Prerelease);
        Assert.Equal(1048576, win.Size);
        Assert.Contains("a thing", win.Notes);

        UpdateInfo linux = UpdateService.Newest(json, "0.3.0", linux: true)!;
        Assert.Equal("RomM-Client-0.5.0-x86_64.AppImage", linux.AssetName);
    }

    [Fact]
    public void Nothing_is_offered_when_this_is_the_newest_or_the_newer_release_has_no_package_or_is_a_draft()
    {
        Assert.Null(UpdateService.Newest(Feed(Release("v0.3.0", assets: ["RommClient-Setup-0.3.0.exe"])), "0.3.0", false));
        Assert.Null(UpdateService.Newest(Feed(Release("v0.4.0", assets: ["notes.txt"])), "0.3.0", false));
        Assert.Null(UpdateService.Newest(Feed(Release("v0.4.0", draft: true, assets: ["RommClient-Setup-0.4.0.exe"])), "0.3.0", false));
        Assert.Null(UpdateService.Newest(Feed(Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe"])), "0.3.0", linux: true));   // only a Windows file
        Assert.Null(UpdateService.Newest("[]", "0.3.0", false));
        Assert.Null(UpdateService.Newest("{}", "0.3.0", false));
    }

    [Fact]
    public void A_release_without_its_checksums_is_not_offered()
    {
        // GitHub's API also lists a release whose installers are still being built; it has no SHA256SUMS.txt yet.
        string json = Feed(
            Release("v0.5.0", assets: ["RommClient-Setup-0.5.0.exe"]),
            Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe", "SHA256SUMS.txt"]));

        Assert.Equal("0.4.0", UpdateService.Newest(json, "0.3.0", false)!.Version);
    }

    [Fact]
    public async Task Asking_for_an_update_reads_the_list_file()
    {
        FakeHandler handler = new(NewerFeed);
        using (HttpClient http = new(handler))
        {
            UpdateInfo? update = await UpdateService.CheckAsync(http, "0.3.0", false, CancellationToken.None);
            Assert.Equal("0.4.0", update!.Version);
            Assert.Equal(UpdateService.ListUrl, handler.Requested.Single());   // the plain file: GitHub's API (and its limit) is not touched
            Assert.Equal("https://raw.githubusercontent.com/stevejackson80/RomM-Client/release-list/releases.json", UpdateService.ListUrl);
            Assert.Equal("https://api.github.com/repos/stevejackson80/RomM-Client/releases?per_page=20", UpdateService.ApiUrl);
        }
    }

    /// <summary>Answers each address as the test says; anything else is "not found".</summary>
    private sealed class Routes2(Func<string, HttpResponseMessage?> answer) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri!.ToString();
            Requested.Add(url);
            return Task.FromResult(answer(url) ?? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }

    private static HttpResponseMessage Ok(string body) => new(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) };

    private static string NewerFeed => Feed(Release("v0.4.0", assets: ["RommClient-Setup-0.4.0.exe", "SHA256SUMS.txt"]));

    [Fact]
    public async Task When_the_list_file_is_not_there_GitHubs_API_is_asked_instead()
    {
        Routes2 handler = new(url => url == UpdateService.ApiUrl ? Ok(NewerFeed) : null);   // the file answers 404
        using (HttpClient http = new(handler))
        {

            UpdateInfo? update = await UpdateService.CheckAsync(http, "0.3.0", false, CancellationToken.None);

            Assert.Equal("0.4.0", update!.Version);
            Assert.Equal([UpdateService.ListUrl, UpdateService.ApiUrl], handler.Requested);
        }
    }

    [Fact]
    public async Task A_list_file_that_is_not_a_list_is_ignored_in_favour_of_the_API()
    {
        Routes2 handler = new(url => url == UpdateService.ListUrl ? Ok("<html>not json</html>") : Ok(NewerFeed));
        using (HttpClient http = new(handler))
        {
            Assert.Equal("0.4.0", (await UpdateService.CheckAsync(http, "0.3.0", false, CancellationToken.None))!.Version);
            Assert.Equal(2, handler.Requested.Count);
        }
    }

    [Fact]
    public async Task The_list_file_alone_answers_when_it_is_there_even_if_it_says_nothing_is_newer()
    {
        Routes2 handler = new(url => url == UpdateService.ListUrl ? Ok(Feed(Release("v0.3.0", assets: ["RommClient-Setup-0.3.0.exe"]))) : null);
        using (HttpClient http = new(handler))
        {
            Assert.Null(await UpdateService.CheckAsync(http, "0.3.0", false, CancellationToken.None));
            Assert.Equal([UpdateService.ListUrl], handler.Requested);
        }
    }

    private static HttpResponseMessage Limited(System.Net.HttpStatusCode status, long? reset)
    {
        HttpResponseMessage r = new(status);
        r.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
        if (reset is { } at) r.Headers.TryAddWithoutValidation("X-RateLimit-Reset", at.ToString());
        return r;
    }

    [Fact]
    public async Task GitHub_refusing_for_too_many_requests_is_reported_as_that_with_the_time_it_resets()
    {
        DateTimeOffset at = new(2026, 11, 14, 20, 9, 18, TimeSpan.Zero);
        using (HttpClient http = new(new Routes2(url => url == UpdateService.ApiUrl ? Limited(System.Net.HttpStatusCode.Forbidden, at.ToUnixTimeSeconds()) : null)))
        {

            UpdateRateLimitedException ex = await Assert.ThrowsAsync<UpdateRateLimitedException>(() => UpdateService.CheckAsync(http, "0.3.0", false, CancellationToken.None));
            Assert.Equal(at, ex.ResetsAt);
        }
    }

    [Fact]
    public async Task A_429_is_a_rate_limit_too_even_without_a_reset_time()
    {
        using (HttpClient http = new(new Routes2(url => url == UpdateService.ApiUrl ? new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests) : null)))
        {
            UpdateRateLimitedException ex = await Assert.ThrowsAsync<UpdateRateLimitedException>(() => UpdateService.CheckAsync(http, "0.3.0", false, CancellationToken.None));
            Assert.Null(ex.ResetsAt);
        }
    }

    [Fact]
    public async Task Other_refusals_are_not_mistaken_for_a_rate_limit()
    {
        // 403 with requests to spare.
        using (HttpClient http = new(new Routes2(url => url == UpdateService.ApiUrl ? new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden) : null)))
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => UpdateService.CheckAsync(http, "0.3.0", false, CancellationToken.None));
        }
    }

    /// <summary>A web handler that answers every request with a fixed body and keeps the requests.</summary>
    private sealed class FakeHandler(string body) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    // ------------------------------------------------------------------ when it is offered

    private static UpdateInfo Update(string version) => new(version, "n", "", default, true, "a", "u", 0, "s");

    [Fact]
    public void At_start_up_an_ignored_version_is_not_offered_again_but_a_newer_one_is()
    {
        AppSettings settings = new();
        DateTimeOffset now = new(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);
        Assert.True(UpdatePolicy.ShouldOffer(settings, Update("0.4.0"), now, askedByUser: false));

        UpdatePolicy.Ignore(settings, Update("0.4.0"));
        Assert.False(UpdatePolicy.ShouldOffer(settings, Update("0.4.0"), now, askedByUser: false));
        Assert.True(UpdatePolicy.ShouldOffer(settings, Update("0.5.0"), now, askedByUser: false));
    }

    [Fact]
    public void Asking_from_the_menu_shows_the_update_even_if_it_was_ignored_or_postponed()
    {
        AppSettings settings = new();
        DateTimeOffset now = DateTimeOffset.Now;
        UpdatePolicy.Ignore(settings, Update("0.4.0"));
        UpdatePolicy.RemindLater(settings, now);
        Assert.True(UpdatePolicy.ShouldOffer(settings, Update("0.4.0"), now, askedByUser: true));
    }

    [Fact]
    public void Remind_me_later_stays_quiet_for_six_hours()
    {
        AppSettings settings = new();
        DateTimeOffset now = new(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);
        UpdatePolicy.RemindLater(settings, now);

        Assert.False(UpdatePolicy.ShouldOffer(settings, Update("0.4.0"), now.AddMinutes(1), false));
        Assert.False(UpdatePolicy.ShouldOffer(settings, Update("0.4.0"), now.AddHours(5.9), false));
        Assert.True(UpdatePolicy.ShouldOffer(settings, Update("0.4.0"), now.AddHours(6), false));
        Assert.Equal(TimeSpan.FromHours(6), UpdatePolicy.RemindDelay);
    }

    [Fact]
    public void The_choices_survive_a_restart()
    {
        string file = Path.Combine(_dir, "settings.json");
        SettingsStore store = new(file);
        AppSettings settings = new();
        UpdatePolicy.Ignore(settings, Update("0.4.0"));
        UpdatePolicy.RemindLater(settings, new DateTimeOffset(2026, 11, 13, 12, 0, 0, TimeSpan.Zero));
        store.Save(settings);

        AppSettings loaded = new SettingsStore(file).Load();
        Assert.Equal("0.4.0", loaded.IgnoredUpdateVersion);
        Assert.Equal(new DateTimeOffset(2026, 11, 13, 18, 0, 0, TimeSpan.Zero), loaded.UpdateRemindAfter);
        Assert.True(new AppSettings().CheckForUpdates);   // on unless the player turns it off
    }

    // ------------------------------------------------------------------ installing

    [Fact]
    public void A_download_is_checked_against_the_releases_checksums()
    {
        string sums = "abc123  RomM-Client-0.4.0-x86_64.AppImage\nDEF456 *RommClient-Setup-0.4.0.exe\n";
        Assert.Equal("abc123", UpdateInstaller.ChecksumFor(sums, "RomM-Client-0.4.0-x86_64.AppImage"));
        Assert.Equal("def456", UpdateInstaller.ChecksumFor(sums, "RommClient-Setup-0.4.0.exe"));   // also the "binary" form with a star
        Assert.Null(UpdateInstaller.ChecksumFor(sums, "other.exe"));
    }

    [Fact]
    public async Task A_download_that_does_not_match_its_checksum_is_deleted_and_refused()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("the update");
        byte[] good = System.Security.Cryptography.SHA256.HashData(bytes);
        UpdateInfo update = new("0.4.0", "n", "", default, true, "RommClient-Setup-0.4.0.exe", "https://example.test/f.exe", bytes.Length, "https://example.test/SHA256SUMS.txt");

        Routes handler = new(bytes, $"{Convert.ToHexString(good).ToLowerInvariant()}  RommClient-Setup-0.4.0.exe\n");
        using (HttpClient http = new(handler))
        {
            string path = await UpdateInstaller.DownloadAsync(http, update, Path.Combine(_dir, "ok"), null, CancellationToken.None);
            Assert.Equal("the update", File.ReadAllText(path));

            Routes bad = new(bytes, "0000000000000000000000000000000000000000000000000000000000000000  RommClient-Setup-0.4.0.exe\n");
            using (HttpClient http2 = new(bad))
            {
                await Assert.ThrowsAsync<InvalidDataException>(() => UpdateInstaller.DownloadAsync(http2, update, Path.Combine(_dir, "bad"), null, CancellationToken.None));
                Assert.False(File.Exists(Path.Combine(_dir, "bad", "RommClient-Setup-0.4.0.exe")));
            }
        }
    }

    [Theory]
    [InlineData("")]                    // the checksum file is empty
    [InlineData("abc123  other.exe\n")] // it does not name this download
    public async Task A_download_with_no_checksum_to_check_it_against_is_refused_and_not_kept(string sums)
    {
        byte[] bytes = Encoding.UTF8.GetBytes("the update");
        UpdateInfo update = new("0.4.0", "n", "", default, true, "RommClient-Setup-0.4.0.exe", "https://example.test/f.exe", bytes.Length, "https://example.test/SHA256SUMS.txt");

        using (HttpClient http = new(new Routes(bytes, sums)))
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => UpdateInstaller.DownloadAsync(http, update, _dir, null, CancellationToken.None));
        }
        Assert.False(File.Exists(Path.Combine(_dir, "RommClient-Setup-0.4.0.exe")));
    }

    [Fact]
    public async Task When_the_checksums_cannot_be_fetched_nothing_is_left_behind()
    {
        UpdateInfo update = new("0.4.0", "n", "", default, true, "RommClient-Setup-0.4.0.exe", "https://example.test/f.exe", 1, "https://example.test/SHA256SUMS.txt");
        Routes2 handler = new(url => url == update.AssetUrl ? Ok("the update") : null);   // the checksums answer 404

        using (HttpClient http = new(handler))
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => UpdateInstaller.DownloadAsync(http, update, _dir, null, CancellationToken.None));
        }
        Assert.False(File.Exists(Path.Combine(_dir, "RommClient-Setup-0.4.0.exe")));
    }

    [Fact]
    public async Task A_download_only_takes_the_installers_name_once_it_has_been_checked()
    {
        UpdateInfo update = new("0.4.0", "n", "", default, true, "RommClient-Setup-0.4.0.exe", "https://example.test/f.exe", 1, "https://example.test/SHA256SUMS.txt");
        string runnable = Path.Combine(_dir, update.AssetName);
        File.WriteAllText(runnable, "checked earlier");

        Routes handler = new(Encoding.UTF8.GetBytes("not what was published"), new string('0', 64) + "  RommClient-Setup-0.4.0.exe\n");
        using (HttpClient http = new(handler))
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => UpdateInstaller.DownloadAsync(http, update, _dir, null, CancellationToken.None));
        }

        Assert.Equal("checked earlier", File.ReadAllText(runnable));   // never overwritten by the unchecked bytes
        Assert.Equal([runnable], Directory.GetFiles(_dir));             // and nothing else is left behind
    }

    /// <summary>A web handler that answers the file and its checksum list the test needs.</summary>
    private sealed class Routes(byte[] file, string sums) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = request.RequestUri!.AbsolutePath.EndsWith("SHA256SUMS.txt") ? new StringContent(sums) : new ByteArrayContent(file),
            });
    }

    [Fact]
    public void The_windows_installer_upgrades_this_copy_in_place_and_starts_it_again()
    {
        string normal = UpdateInstaller.WindowsArguments(@"C:\Users\me\AppData\Local\Programs\RomM-Client\", installedByInstaller: true);
        Assert.Contains("/SILENT", normal);
        Assert.Contains("/RELAUNCH=1", normal);
        Assert.Contains("\"/DIR=C:\\Users\\me\\AppData\\Local\\Programs\\RomM-Client\"", normal);
        Assert.DoesNotContain("/PORTABLE=1", normal);

        string portable = UpdateInstaller.WindowsArguments(@"D:\Games\RomM-Client", installedByInstaller: false);
        Assert.Contains("/PORTABLE=1", portable);   // no marker: it was a portable copy, and stays one
    }

    [Fact]
    public void A_running_appimage_is_replaced_by_the_new_one()
    {
        string current = Path.Combine(_dir, "RomM-Client.AppImage");
        string downloaded = Path.Combine(_dir, "dl", "RomM-Client-0.4.0-x86_64.AppImage");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        File.WriteAllText(current, "old");
        File.WriteAllText(downloaded, "new");

        UpdateInstaller.ReplaceAppImage(downloaded, current);

        Assert.Equal("new", File.ReadAllText(current));
        Assert.False(File.Exists(downloaded));
        Assert.False(File.Exists(current + ".update"));
        if (!OperatingSystem.IsWindows()) Assert.True(File.GetUnixFileMode(current).HasFlag(UnixFileMode.UserExecute));
    }

    [Fact]
    public void A_copy_that_cannot_replace_itself_keeps_the_download_for_the_player()
    {
        string file = Path.Combine(_dir, "x.AppImage");
        File.WriteAllText(file, "x");
        Assert.Equal(UpdateInstaller.Outcome.SavedForManualInstall, UpdateInstaller.Apply(file, linux: true, _dir, runningAppImage: null));
        Assert.True(File.Exists(file));
    }

    // ------------------------------------------------------------------ the notes shown

    [Fact]
    public void Release_notes_are_shortened_to_plain_text()
    {
        string notes = "## What's new in v0.3.0\n\n### Wii games\n- **Wii Remote** on your [controller](https://x.test)\n\n| Wii | Pad |\n|---|---|\n| A | A |\n\nSome `code` here.";
        string text = UpdateNotes.Summarize(notes);
        Assert.Contains("What's new in v0.3.0", text);
        Assert.Contains("\u2022 Wii Remote on your controller", text);
        Assert.DoesNotContain("|", text);
        Assert.DoesNotContain("**", text);
        Assert.DoesNotContain("##", text);
        Assert.DoesNotContain("https://", text);
        Assert.Contains("Some code here.", text);
    }

    [Fact]
    public void Long_notes_are_cut_with_an_ellipsis()
    {
        string notes = string.Join("\n", Enumerable.Range(1, 50).Select(i => "- item " + i));
        string text = UpdateNotes.Summarize(notes, maxLines: 5);
        Assert.Equal(5 + 1, text.Split('\n').Length);
        Assert.EndsWith("\u2026", text);
        Assert.Equal("", UpdateNotes.Summarize(null));
    }

    [Fact]
    public void The_notes_are_split_into_blocks_with_their_markdown_removed()
    {
        string notes = """
            ## What's new in v0.5.0

            ### Choose the emulator
            - Press **Y / F4** on a [platform](https://x.test) and choose `Emulator`.
              - A nested point.
            - Second point.

            Some text after the list.

            | Wii | Controller |
            |---|---|
            | A / B | A (south) |

            ---
            **Windows:** run the installer.
            """;
        IReadOnlyList<NoteBlock> blocks = UpdateNotes.Blocks(notes);

        Assert.Equal(
        [
            (NoteKind.Heading, "What's new in v0.5.0"),
            (NoteKind.Subheading, "Choose the emulator"),
            (NoteKind.Bullet, "Press Y / F4 on a platform and choose Emulator."),
            (NoteKind.SubBullet, "A nested point."),
            (NoteKind.Bullet, "Second point."),
            (NoteKind.Paragraph, "Some text after the list."),
            (NoteKind.Row, "Wii  \u2014  Controller"),
            (NoteKind.Row, "A / B  \u2014  A (south)"),               // the |---|---| line is dropped
            (NoteKind.Paragraph, "Windows: run the installer."),       // the rule is dropped
        ], blocks.Select(b => (b.Kind, b.Text)));
        Assert.All(blocks, b => Assert.DoesNotMatch(@"\*\*|`|\]\(|^#", b.Text));
    }

    [Fact]
    public void Nothing_is_cut_from_long_notes_and_empty_notes_give_no_blocks()
    {
        string notes = string.Join("\n", Enumerable.Range(1, 80).Select(i => "- item " + i));
        Assert.Equal(80, UpdateNotes.Blocks(notes).Count);          // unlike the short summary, which stops after a few lines
        Assert.Empty(UpdateNotes.Blocks(null));
        Assert.Empty(UpdateNotes.Blocks("  \n\n"));
    }
}
