using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RommClient.Api.Data;
using RommClient.Api.GitHub;
using RommClient.Contracts;

namespace RommClient.Api.Tests;

public sealed class ReportEndpointTests : IDisposable
{
    private readonly ApiFactory _api = new();
    private readonly HttpClient _http;

    public ReportEndpointTests() => _http = _api.CreateClient();

    public void Dispose() { _http.Dispose(); _api.Dispose(); }

    private static ClientInfo Client => new() { AppVersion = "0.8.3", Os = "Windows 11 (10.0.26100)", Architecture = "X64" };

    private Task<HttpResponseMessage> Post(string path, object body) =>
        _http.PostAsync("/api/reports/" + path, JsonContent.Create(body, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private Task<List<Report>> Stored() => _api.WithDb(db => db.Reports.AsNoTracking().OrderBy(r => r.CreatedAt).ToListAsync());

    // ---- errors

    [Fact]
    public async Task An_error_report_is_stored_and_answered_with_its_reference()
    {
        HttpResponseMessage response = await Post("errors", new ErrorReport
        {
            Client = Client, Title = "PCSX2 closed unexpectedly", Message = "It exited with code 1.", Details = "line one\r\nline two",
            Platform = "PlayStation 2", Emulator = "PCSX2", Note = "Happened on the second try.",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        JsonElement receipt = await Json(response);
        Report stored = Assert.Single(await Stored());
        Assert.Equal(stored.Id, receipt.GetProperty("id").GetGuid());
        Assert.Equal(stored.Reference, receipt.GetProperty("reference").GetString());
        Assert.False(receipt.TryGetProperty("issueUrl", out _));   // an error is not opened on GitHub
        Assert.Equal(ReportKind.Error, stored.Kind);
        Assert.Equal("PCSX2 closed unexpectedly", stored.Title);
        Assert.Equal("line one\nline two", stored.Details);          // line endings made the same
        Assert.Equal(("0.8.3", "X64", "PlayStation 2", "PCSX2"), (stored.AppVersion, stored.Architecture, stored.Platform, stored.Emulator));
        Assert.Equal(ForwardStatus.NotApplicable, stored.Forward);
        Assert.Equal(_api.Clock.GetUtcNow().UtcDateTime, stored.CreatedAt);
        Assert.Empty(_api.GitHub.Created);
    }

    [Fact]
    public async Task A_long_log_keeps_its_end_and_says_the_start_was_left_out()
    {
        string log = string.Join('\n', Enumerable.Range(1, 5000).Select(i => $"line {i}"));
        Assert.True(log.Length > ReportLimits.Details);

        await Post("errors", new ErrorReport { Client = Client, Title = "t", Message = "m", Details = log });

        Report stored = Assert.Single(await Stored());
        Assert.StartsWith("…(earlier lines left out)", stored.Details);
        Assert.EndsWith("line 5000", stored.Details);
        Assert.True(stored.Details!.Length <= ReportLimits.Details + 40);
    }

    [Fact]
    public async Task Control_characters_are_removed_from_what_is_stored()
    {
        await Post("errors", new ErrorReport { Client = Client, Title = "bell\u0007 and null\u0000", Message = "ok\tfine" });
        Report stored = Assert.Single(await Stored());
        Assert.Equal("bell and null", stored.Title);
        Assert.Equal("ok\tfine", stored.Message);
    }

    // ---- feedback

    [Fact]
    public async Task Feedback_with_a_rating_and_a_contact_address_is_stored()
    {
        HttpResponseMessage response = await Post("feedback", new FeedbackReport { Client = Client, Rating = 4, Message = "Lovely app.", Contact = "me@example.com" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Report stored = Assert.Single(await Stored());
        Assert.Equal((ReportKind.Feedback, 4, "me@example.com"), (stored.Kind, stored.Rating, stored.Contact));
        Assert.Empty(_api.GitHub.Created);   // feedback stays here
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task A_rating_outside_1_to_5_is_refused(int rating)
    {
        HttpResponseMessage response = await Post("feedback", new FeedbackReport { Client = Client, Rating = rating, Message = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await Json(response)).GetProperty("errors").TryGetProperty("rating", out _));
        Assert.Empty(await Stored());
    }

    [Theory]
    [InlineData("not-an-address")]
    [InlineData("two@@example.com")]
    [InlineData("spaces in@example.com")]
    [InlineData("a@b")]
    public async Task A_contact_that_is_not_an_email_address_is_refused(string contact)
    {
        HttpResponseMessage response = await Post("feedback", new FeedbackReport { Client = Client, Message = "x", Contact = contact });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await Json(response)).GetProperty("errors").TryGetProperty("contact", out _));
    }

    // ---- issues

    [Fact]
    public async Task An_issue_from_the_reporting_wizard_keeps_its_area_emulator_and_platform_and_each_report_gets_its_own_short_reference()
    {
        JsonElement first = await Json(await Post("issues", new IssueReport
        {
            Client = Client, Title = "Game closes", Description = "Problem area: An emulator · Dolphin",
            Area = "An emulator", Emulator = "Dolphin", Platform = "GameCube", Details = "== Controller ==\nName: Pad",
        }));
        JsonElement second = await Json(await Post("issues", new IssueReport { Client = Client, Title = "Another", Description = "Problem area: Something else", Area = "Something else" }));

        List<Report> reports = await Stored();
        Report stored = reports.Single(r => r.Title == "Game closes");
        Assert.Equal(("An emulator", "Dolphin", "GameCube"), (stored.Area, stored.Emulator, stored.Platform));
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", first.GetProperty("reference").GetString()!);
        Assert.NotEqual(first.GetProperty("reference").GetString(), second.GetProperty("reference").GetString());
        Assert.Equal(first.GetProperty("reference").GetString(), stored.Reference);

        (string _, string? body) = _api.GitHub.Created.First();
        Assert.Contains("- Area: An emulator", body);
        Assert.Contains("- Emulator: Dolphin", body);
        Assert.Contains("- Platform: GameCube", body);
        Assert.Contains($"Report reference: `{stored.Reference}`", body);
    }

    [Fact]
    public async Task An_issue_report_is_opened_on_GitHub_without_the_contact_address_and_the_answer_says_where()
    {
        HttpResponseMessage response = await Post("issues", new IssueReport
        {
            Client = Client, Title = "Game won't start", Description = "Nothing happens. Hi @someone, see #12.",
            StepsToReproduce = "1. Open the game", Contact = "me@example.com",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("https://github.com/example/repo/issues/101", (await Json(response)).GetProperty("issueUrl").GetString());

        Report stored = Assert.Single(await Stored());
        Assert.Equal((ForwardStatus.Forwarded, 101), (stored.Forward, stored.IssueNumber));
        Assert.Equal("me@example.com", stored.Contact);                // kept here

        (string? title, string? body) = Assert.Single(_api.GitHub.Created);
        Assert.Equal("[Client] Game won't start", title);
        Assert.DoesNotContain("me@example.com", body);               // never in the public place
        Assert.DoesNotContain("@someone", body, StringComparison.Ordinal);                      // cannot mention anyone
        Assert.Contains("@​someone", body, StringComparison.Ordinal);
        Assert.Contains("#​12", body, StringComparison.Ordinal);
        Assert.Contains(stored.Reference!, body);                    // the short reference, not the long id
        Assert.DoesNotContain(stored.Id.ToString(), body);
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", stored.Reference!);
        Assert.Contains("1. Open the game", body);
    }

    [Fact]
    public async Task When_GitHub_is_down_the_issue_is_stored_and_waits_to_be_tried_again()
    {
        _api.GitHub.Failure = new GitHubException("GitHub answered 503", retryable: true);

        HttpResponseMessage response = await Post("issues", new IssueReport { Client = Client, Title = "t", Description = "d" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False((await Json(response)).TryGetProperty("issueUrl", out _));
        Report stored = Assert.Single(await Stored());
        Assert.Equal(ForwardStatus.Pending, stored.Forward);
        Assert.Equal(1, stored.ForwardAttempts);
        Assert.Equal(_api.Clock.GetUtcNow().UtcDateTime.AddMinutes(2), stored.NextForwardAt);
        Assert.Contains("503", stored.ForwardError);
    }

    [Fact]
    public async Task A_refusal_that_will_not_change_marks_the_issue_failed_but_keeps_the_report()
    {
        _api.GitHub.Failure = new GitHubException("GitHub answered 401", retryable: false);
        await Post("issues", new IssueReport { Client = Client, Title = "t", Description = "d" });
        Report stored = Assert.Single(await Stored());
        Assert.Equal(ForwardStatus.Failed, stored.Forward);
    }

    [Fact]
    public async Task With_no_GitHub_token_an_issue_is_stored_and_waits()
    {
        _api.GitHub.Enabled = false;
        HttpResponseMessage response = await Post("issues", new IssueReport { Client = Client, Title = "t", Description = "d" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Report stored = Assert.Single(await Stored());
        Assert.Equal((ForwardStatus.Pending, 0), (stored.Forward, stored.ForwardAttempts));
    }

    // ---- refusals

    [Fact]
    public async Task Missing_and_too_long_fields_are_named_in_the_refusal()
    {
        HttpResponseMessage response = await Post("issues", new IssueReport { Client = new ClientInfo(), Title = " ", Description = new string('x', ReportLimits.Description + 1) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        JsonElement errors = (await Json(response)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("title", out _));
        Assert.True(errors.TryGetProperty("description", out JsonElement tooLong));
        Assert.Contains("too long", tooLong[0].GetString());
        Assert.True(errors.TryGetProperty("client.appVersion", out _));
        Assert.Empty(await Stored());
        Assert.Empty(_api.GitHub.Created);
    }

    [Fact]
    public async Task A_request_with_no_body_is_refused()
    {
        HttpResponseMessage response = await _http.PostAsync("/api/reports/errors", new StringContent("", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_request_over_the_size_limit_is_refused()
    {
        string big = new('a', ReportLimits.RequestBytes + 10);
        HttpResponseMessage response = await _http.PostAsync("/api/reports/feedback", new StringContent($$"""{"client":{"appVersion":"1"},"message":"{{big}}"}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(await Stored());
    }

    [Theory]
    [InlineData("errors")]
    [InlineData("feedback")]
    [InlineData("issues")]
    public async Task Nothing_can_be_read_back(string kind)
    {
        await Post(kind, kind == "feedback" ? new FeedbackReport { Client = Client, Message = "m" } : new IssueReport { Client = Client, Title = "t", Description = "d" });
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _http.GetAsync("/api/reports/" + kind)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/reports/" + Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task The_health_check_answers()
    {
        HttpResponseMessage response = await _http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}

public sealed class RateLimitTests
{
    [Fact]
    public async Task A_sender_over_the_limit_is_told_to_wait()
    {
        using (ApiFactory api = new() { RateLimit = 3 })
        {
            using (HttpClient http = api.CreateClient())
            {
                JsonContent report = JsonContent.Create(new FeedbackReport { Client = new ClientInfo { AppVersion = "1" }, Message = "m" }, options: new JsonSerializerOptions(JsonSerializerDefaults.Web));

                for (int i = 0; i < 3; i++)
                    Assert.Equal(HttpStatusCode.Created, (await http.PostAsync("/api/reports/feedback", Again(report))).StatusCode);

                HttpResponseMessage refused = await http.PostAsync("/api/reports/feedback", Again(report));
                Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
                Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero);
                Assert.Equal(3, await api.WithDb(db => db.Reports.CountAsync()));   // the refused one was not stored
            }
        }
    }

    private static HttpContent Again(JsonContent source) =>
        new StringContent(source.ReadAsStringAsync().Result, Encoding.UTF8, "application/json");
}
