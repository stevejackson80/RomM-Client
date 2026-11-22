using System.Net;
using System.Text;
using System.Text.Json;
using RommClient.Contracts;
using RommFrontend.Core.Reports;
using RommFrontend.Core.Storage;
using RommFrontend.Core.Updates;

namespace RommFrontend.Tests;

public sealed class RedactorTests
{
    private static Redactor Make() => new("https://romm.example.org:8443/", ["hunter2-secret"], ["alice", "Bob"],
        @"C:\Users\steve", "steve", "STEVES-PC");

    [Fact]
    public void The_server_address_in_any_form_is_removed()
    {
        Redactor r = Make();
        Assert.Equal("GET [server]/api/roms failed", r.Clean("GET https://romm.example.org:8443/api/roms failed"));
        Assert.Equal("cannot reach [server]", r.Clean("cannot reach romm.example.org"));
        Assert.Equal("cannot reach [server]", r.Clean("cannot reach ROMM.EXAMPLE.ORG:8443"));
    }

    [Fact]
    public void The_profile_folder_user_name_and_computer_name_are_removed()
    {
        Redactor r = Make();
        Assert.Equal(@"~\AppData\x failed", r.Clean(@"C:\Users\steve\AppData\x failed"));
        Assert.Equal("~/AppData/x failed", r.Clean("C:/Users/steve/AppData/x failed"));
        Assert.Equal("[user] is at [computer]", r.Clean("steve is at STEVES-PC"));
    }

    [Fact]
    public void Names_are_replaced_as_whole_words_only()
    {
        Redactor r = Make();
        Assert.Equal("[user] and [user] logged in", r.Clean("alice and Bob logged in"));
        Assert.Equal("tell me, ok", new Redactor(null, [], ["me"], null, null, null).Clean("tell me, ok"));   // too short a name would wreck ordinary words
        Assert.Equal("malice, bobcat, stevens", r.Clean("malice, bobcat, stevens"));   // inside other words: untouched
    }

    [Fact]
    public void Passwords_and_tokens_are_removed()
    {
        Redactor r = Make();
        Assert.Equal("login with [secret] failed", r.Clean("login with hunter2-secret failed"));
        Assert.Equal("Authorization: Bearer [token]", r.Clean("Authorization: Bearer abcdEFGH1234.xyz-_"));
        Assert.Equal("https://[credentials]@host/x", r.Clean("https://bob:pa55w0rd@host/x"));
    }

    [Fact]
    public void Email_addresses_and_private_network_addresses_are_removed()
    {
        Redactor r = Make();
        Assert.Equal("mail [email] now", r.Clean("mail someone@example.com now"));
        Assert.Equal("server at [address]:8080", r.Clean("server at 192.168.1.20:8080"));
        Assert.Equal("[address]", r.Clean("10.0.0.5"));
        Assert.Equal("[address]", r.Clean("172.16.4.9"));
    }

    [Fact]
    public void Ordinary_text_and_version_numbers_are_left_alone()
    {
        Redactor r = Make();
        const string text = "RPCS3 exited with code 1 after 4 s on Windows 10.0.26100.9974 (X64); core 1.17.0; 172.40.1.1";
        Assert.Equal(text, r.Clean(text));
    }

    [Fact]
    public void Blank_text_is_null_and_a_redactor_with_nothing_to_hide_changes_nothing()
    {
        Assert.Null(Make().Clean("  "));
        Assert.Null(Make().Clean(null));
        Assert.Equal("hello", new Redactor(null, [], [], null, null, null).Clean("hello"));
    }

    [Fact]
    public void A_short_secret_is_not_used_because_it_would_wreck_ordinary_words()
    {
        Redactor r = new(null, ["ab"], [], null, null, null);
        Assert.Equal("a table and a cab", r.Clean("a table and a cab"));
    }
}

public sealed class ActivityLogTests
{
    [Fact]
    public void Recent_events_are_kept_in_order_up_to_a_limit_and_cut_to_one_line()
    {
        ActivityLog log = new(capacity: 3);
        log.Add("one");
        log.Add("two\nsecond line is dropped");
        log.Add(new string('x', 500));
        log.Add("four");
        log.Add("  ");

        IReadOnlyList<string> lines = log.Recent();
        Assert.Equal(3, lines.Count);
        Assert.EndsWith("two", lines[0]);
        Assert.EndsWith("…", lines[1]);
        Assert.True(lines[1].Length < 330);
        Assert.EndsWith("four", lines[2]);
        Assert.Single(log.Recent(1));
    }
}

public sealed class ReportServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-reports-" + Guid.NewGuid().ToString("N"));
    private readonly AppSettings _settings = new() { ServerUrl = "https://romm.example.org", Username = "alice", ReportsUrl = "https://reports.example.test" };
    private readonly ActivityLog _activity = new();

    public ReportServiceTests() => _settings.SetSecret("hunter2-secret");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class Recording(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return answer(request);
        }
    }

    private ReportService Service(Recording handler) => new(_settings, _activity, () => ["bob"], new HttpClient(handler));

    private static HttpResponseMessage Created(Guid id) => new(HttpStatusCode.Created) { Content = new StringContent($$"""{"id":"{{id}}"}""", Encoding.UTF8, "application/json") };

    // ---- where reports go

    [Theory]
    [InlineData("https://reports.example.test", true)]
    [InlineData("https://reports.example.test/", true)]
    [InlineData("http://localhost:5080", true)]
    [InlineData("http://127.0.0.1:5080", true)]
    [InlineData("http://anything.localhost", true)]
    [InlineData("http://reports.example.test", false)]   // plain http across a network: never
    [InlineData("ftp://reports.example.test", false)]
    [InlineData("not a url", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Reports_only_go_to_https_or_to_this_computer(string? url, bool ok) => Assert.Equal(ok, ReportService.ValidBase(url) is not null);

    [Fact]
    public void With_no_setting_reports_go_to_the_built_in_address_and_can_be_turned_off()
    {
        _settings.ReportsUrl = "";
        ReportService service = new(_settings, _activity);
        Assert.True(service.IsAvailable);
        Assert.Equal(new Uri("https://api-romm-client.ijacks.co.uk/"), service.BaseUrl);
        Assert.Equal("https://api-romm-client.ijacks.co.uk", ReportService.DefaultUrl);

        _settings.ReportsUrl = "https://reports.example.test";
        Assert.Equal(new Uri("https://reports.example.test/"), service.BaseUrl);   // the setting wins

        foreach (string? off in new[] { "off", "OFF", "  Off " })
        {
            _settings.ReportsUrl = off;
            Assert.False(service.IsAvailable);
        }

        _settings.ReportsUrl = "http://reports.example.test";   // not safe: neither offered nor quietly replaced by the built-in address
        Assert.False(service.IsAvailable);
    }

    [Fact]
    public async Task When_reporting_is_off_nothing_is_sent()
    {
        _settings.ReportsUrl = ReportService.Off;
        Recording handler = new(_ => Created(Guid.NewGuid()));
        ReportResult result = await Service(handler).SendAsync(Service(handler).NewFeedback(5, "hi", null));
        Assert.False(result.Ok);
        Assert.Empty(handler.Requests);
    }

    // ---- building

    [Fact]
    public void A_report_carries_the_app_version_and_system_and_nothing_that_names_the_player()
    {
        ClientInfo client = Service(new Recording(_ => Created(Guid.NewGuid()))).Client();
        Assert.Equal(UpdateService.CurrentVersion, client.AppVersion);
        Assert.False(string.IsNullOrWhiteSpace(client.Os));
        Assert.False(string.IsNullOrWhiteSpace(client.Architecture));
    }

    [Fact]
    public void What_is_personal_is_taken_out_of_every_text_but_the_players_own_email()
    {
        ReportService service = Service(new Recording(_ => Created(Guid.NewGuid())));

        ErrorReport error = service.NewError("Sync failed for alice", "GET https://romm.example.org/api/roms: hunter2-secret rejected", "bob at 192.168.0.4", "PlayStation 3", "RPCS3", "my password is hunter2-secret");
        Assert.Equal("Sync failed for [user]", error.Title);
        Assert.Equal("GET [server]/api/roms: [secret] rejected", error.Message);
        Assert.Equal("[user] at [address]", error.Details);
        Assert.Equal("my password is [secret]", error.Note);

        FeedbackReport feedback = service.NewFeedback(4, "alice likes it", "  alice@example.org  ");
        Assert.Equal("[user] likes it", feedback.Message);
        Assert.Equal("alice@example.org", feedback.Contact);   // given on purpose, to be replied to
    }

    [Fact]
    public void Reports_are_cut_to_the_limits_the_service_enforces()
    {
        ReportService service = Service(new Recording(_ => Created(Guid.NewGuid())));
        ErrorReport report = service.NewError(new string('t', 500), new string('m', 9000), new string('d', 100_000) + "END", null, null);

        Assert.Equal(ReportLimits.Title, report.Title.Length);
        Assert.EndsWith("…", report.Title);
        Assert.Equal(ReportLimits.Message, report.Message.Length);
        Assert.StartsWith("…", report.Details);                 // the end of a log is kept
        Assert.EndsWith("END", report.Details);
        Assert.Equal(ReportLimits.Details, report.Details!.Length);
    }

    [Fact]
    public void A_rating_outside_1_to_5_is_left_out()
    {
        ReportService service = Service(new Recording(_ => Created(Guid.NewGuid())));
        Assert.Null(service.NewFeedback(0, "x", null).Rating);
        Assert.Null(service.NewFeedback(6, "x", null).Rating);
        Assert.Equal(3, service.NewFeedback(3, "x", null).Rating);
    }


    [Fact]
    public void A_controller_report_names_the_device_in_its_title_and_carries_the_test_as_its_details_cleaned_like_the_rest()
    {
        ReportService service = Service(new Recording(_ => Created(Guid.NewGuid())));
        IssueReport report = service.NewControllerIssue("XInput Controller", "2dc8:3106", "The right stick is stuck, see romm.example.org", "UID (SDL GUID): 0300fa67\nName: XInput Controller\nraw button 3 pressed", "me@example.com");

        Assert.Equal("Controller: XInput Controller (2dc8:3106)", report.Title);
        Assert.Contains("The right stick is stuck", report.Description);
        Assert.DoesNotContain("romm.example.org", report.Description);
        Assert.Contains("UID (SDL GUID): 0300fa67", report.Details);
        Assert.Equal("me@example.com", report.Contact);
        Assert.Null(report.StepsToReproduce);
    }

    [Fact]
    public void A_controller_test_too_long_for_a_report_is_cut_at_the_limit_keeping_the_end()
    {
        ReportService service = Service(new Recording(_ => Created(Guid.NewGuid())));
        string long_ = string.Join('\n', Enumerable.Range(0, 5000).Select(i => $"+{i}.00s raw button {i % 16} pressed"));
        string details = service.NewControllerIssue("Pad", "0000:0000", "x", long_, null).Details!;
        Assert.True(details.Length <= ReportLimits.Details);
        Assert.EndsWith("pressed", details);
    }

    [Fact]
    public void The_review_of_a_controller_report_says_what_the_details_are()
    {
        ReportService service = Service(new Recording(_ => Created(Guid.NewGuid())));
        IssueReport report = service.NewControllerIssue("Pad", "0000:0000", "stuck", "UID (SDL GUID): abc", null);
        string text = string.Join('\n', ReportPreview.For(report, controller: true).Select(b => b.Text));
        Assert.Contains("Controller report", text);
        Assert.Contains("What is wrong with it", text);
        Assert.Contains("The device and what the test saw", text);
        Assert.DoesNotContain("What the app has been doing recently", text);
    }
    [Fact]
    public void Recent_activity_is_only_attached_when_asked_and_is_cleaned_too()
    {
        _activity.Add("Sync failed: cannot reach romm.example.org");
        ReportService service = Service(new Recording(_ => Created(Guid.NewGuid())));

        Assert.Null(service.NewIssue("t", "d", null, attachActivity: false, null).Details);
        string? details = service.NewIssue("t", "d", null, attachActivity: true, null).Details;
        Assert.Contains("cannot reach [server]", details);
        Assert.DoesNotContain("romm.example.org", details);
    }

    // ---- sending

    [Fact]
    public async Task A_report_is_posted_as_json_to_its_endpoint_and_the_reference_comes_back()
    {
        Guid id = Guid.NewGuid();
        Recording handler = new(_ => Created(id));
        ReportService service = Service(handler);

        ReportResult feedback = await service.SendAsync(service.NewFeedback(5, "Lovely", null));
        ReportResult error = await service.SendAsync(service.NewError("t", "m", null, "SNES", "RetroArch"));
        ReportResult issue = await service.SendAsync(service.NewIssue("t", "d", "1. x", false, "me@example.com"));

        Assert.All(new[] { feedback, error, issue }, r => { Assert.True(r.Ok); Assert.Equal(RommClient.Contracts.ReportReference.FromId(id), r.Reference); });   // this service sends no reference of its own, so one is worked out from the id
        Assert.Equal(["https://reports.example.test/api/reports/feedback", "https://reports.example.test/api/reports/errors", "https://reports.example.test/api/reports/issues"],
            handler.Requests.Select(r => r.Url));

        using (JsonDocument body = JsonDocument.Parse(handler.Requests[2].Body))
        {
            Assert.Equal("t", body.RootElement.GetProperty("title").GetString());
            Assert.Equal("1. x", body.RootElement.GetProperty("stepsToReproduce").GetString());
            Assert.Equal("me@example.com", body.RootElement.GetProperty("contact").GetString());
            Assert.Equal(UpdateService.CurrentVersion, body.RootElement.GetProperty("client").GetProperty("appVersion").GetString());
            Assert.False(body.RootElement.TryGetProperty("details", out _));   // nothing attached: left out, not null
        }
    }

    [Fact]
    public async Task Nothing_personal_is_in_what_is_sent()
    {
        Recording handler = new(_ => Created(Guid.NewGuid()));
        ReportService service = Service(handler);
        await service.SendAsync(service.NewError("Failed", "alice could not log in to https://romm.example.org with hunter2-secret", null, null, null));

        string sent = handler.Requests.Single().Body;
        Assert.DoesNotContain("alice", sent);
        Assert.DoesNotContain("romm.example.org", sent);
        Assert.DoesNotContain("hunter2", sent);
    }

    [Theory]
    [InlineData(429, "a few reports just now")]
    [InlineData(413, "too big")]
    [InlineData(500, "error 500")]
    [InlineData(503, "error 503")]
    public async Task A_refusal_is_reported_in_words(int status, string expected)
    {
        ReportService service = Service(new Recording(_ => new HttpResponseMessage((HttpStatusCode)status)));
        ReportResult result = await service.SendAsync(service.NewFeedback(null, "x", null));
        Assert.False(result.Ok);
        Assert.Contains(expected, result.Problem);
    }

    [Fact]
    public async Task A_report_the_service_does_not_accept_says_which_field()
    {
        HttpResponseMessage problem = new(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"title":"The report could not be accepted.","status":400,"errors":{"message":["This is needed."]}}""", Encoding.UTF8, "application/problem+json"),
        };
        ReportService service = Service(new Recording(_ => problem));
        ReportResult result = await service.SendAsync(service.NewFeedback(null, "x", null));
        Assert.Contains("message: This is needed.", result.Problem);
    }

    [Fact]
    public async Task When_the_service_cannot_be_reached_the_player_is_told_and_nothing_is_thrown()
    {
        ReportService service = Service(new Recording(_ => throw new HttpRequestException("no route")));
        ReportResult result = await service.SendAsync(service.NewFeedback(null, "x", null));
        Assert.False(result.Ok);
        Assert.Contains("can't be reached", result.Problem);
    }

    [Fact]
    public async Task Cancelling_a_send_is_not_reported_as_a_failure()
    {
        using (CancellationTokenSource cts = new())
        {
            ReportService service = Service(new Recording(_ => { cts.Cancel(); throw new TaskCanceledException(); }));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SendAsync(service.NewFeedback(null, "x", null), cts.Token));
        }
    }

    // ---- the setting

    [Fact]
    public void The_address_is_a_setting_shared_by_every_account()
    {
        string file = Path.Combine(_dir, "settings.json");
        string global = Path.Combine(_dir, "app.json");
        SettingsStore store = new(file, global);
        store.Save(new AppSettings { ReportsUrl = "https://reports.example.test" });

        // another account's settings file: the address comes from the shared file
        AppSettings other = new SettingsStore(Path.Combine(_dir, "other.json"), global).Load();
        Assert.Equal("https://reports.example.test", other.ReportsUrl);
        Assert.Equal("", new AppSettings().ReportsUrl);
    }
}

public sealed class ReportPreviewTests
{
    private static readonly ClientInfo Client = new() { AppVersion = "0.8.3", Os = "Windows 11", Architecture = "X64" };

    private static string Text(IReadOnlyList<NoteBlock> blocks) => string.Join("\n", blocks.Select(b => b.Text));

    [Fact]
    public void An_error_report_shows_every_field_that_is_sent_and_leaves_out_the_empty_ones()
    {
        string text = Text(ReportPreview.For(new ErrorReport { Client = Client, Title = "RPCS3 closed unexpectedly", Message = "It exited with code 1.", Platform = "PlayStation 3", Emulator = "RPCS3", Details = "log tail" }));
        Assert.Contains("Nothing is sent until you choose Send", text);
        Assert.Contains("0.8.3", text);
        Assert.Contains("Windows 11, X64", text);
        Assert.Contains("RPCS3 closed unexpectedly", text);
        Assert.Contains("It exited with code 1.", text);
        Assert.Contains("PlayStation 3", text);
        Assert.Contains("log tail", text);
        Assert.DoesNotContain("Your note", text);   // none given
    }

    [Fact]
    public void Feedback_says_the_email_is_private_and_a_problem_report_says_where_it_also_goes()
    {
        string feedback = Text(ReportPreview.For(new FeedbackReport { Client = Client, Rating = 4, Message = "Nice", Contact = "me@example.com" }));
        Assert.Contains("4 out of 5", feedback);
        Assert.Contains("kept private", feedback);

        string issue = Text(ReportPreview.For(new IssueReport { Client = Client, Title = "t", Description = "d", Contact = "me@example.com" }));
        Assert.Contains("not put in the issue", issue);
        Assert.Contains("private issue tracker", issue);
    }
}
