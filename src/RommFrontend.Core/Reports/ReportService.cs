using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization.Metadata;
using RommClient.Contracts;
using RommFrontend.Core.Storage;
using RommFrontend.Core.Updates;

namespace RommFrontend.Core.Reports;

/// <summary>What happened when a report was sent.</summary>
/// <param name="Ok">The service stored it.</param>
/// <param name="Reference">Its short reference (such as K7QM-2XDF), for the player to quote if they write in about it.</param>
/// <param name="Problem">When it was not sent: what to tell the player.</param>
public sealed record ReportResult(bool Ok, string? Reference, string? Problem)
{
    public static ReportResult Sent(string? reference) => new(true, reference, null);

    public static ReportResult Failed(string problem) => new(false, null, problem);
}

/// <summary>
/// Builds and sends error reports, feedback and problem reports to the reports service (see docs/WEBSITE.md). A report is only
/// ever sent because the player asked for it, after they have seen exactly what it contains. What is personal is taken out first
/// (<see cref="Redactor"/>), and the player's server address, user names, passwords and library are never part of one.
/// </summary>
public sealed class ReportService
{
    /// <summary>Where reports go when the player has not set <c>ReportsUrl</c>.</summary>
    public const string DefaultUrl = "https://api-romm-client.ijacks.co.uk";

    /// <summary>The <c>ReportsUrl</c> value that turns reporting off: the app then offers no way to send a report.</summary>
    public const string Off = "off";

    private static readonly HttpClient SharedHttp = CreateHttp();

    private readonly AppSettings _settings;
    private readonly ActivityLog _activity;
    private readonly Func<IEnumerable<string?>> _knownNames;
    private readonly HttpClient _http;

    public ReportService(AppSettings settings, ActivityLog activity, Func<IEnumerable<string?>>? knownNames = null, HttpClient? http = null)
    {
        _settings = settings;
        _activity = activity;
        _knownNames = knownNames ?? (() => []);
        _http = http ?? SharedHttp;
    }

    private static HttpClient CreateHttp()
    {
        HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RomM-Client/" + UpdateService.CurrentVersion);
        return http;
    }

    /// <summary>The address of the reports service, or null when reporting is turned off (or the address is not safe to send to).</summary>
    public Uri? BaseUrl
    {
        get
        {
            string? setting = _settings.ReportsUrl?.Trim();
            if (string.Equals(setting, Off, StringComparison.OrdinalIgnoreCase)) return null;
            return ValidBase(string.IsNullOrEmpty(setting) ? DefaultUrl : setting);
        }
    }

    /// <summary>Whether reporting is on: only then does the app offer it.</summary>
    public bool IsAvailable => BaseUrl is not null;

    /// <summary>
    /// A web address to send reports to: https, or plain http only to this computer (for development). Reports hold text the
    /// player wrote, so they never travel unprotected across a network.
    /// </summary>
    internal static Uri? ValidBase(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || !Uri.TryCreate(text.Trim().TrimEnd('/') + "/", UriKind.Absolute, out Uri? uri)) return null;
        if (uri.Scheme == Uri.UriSchemeHttps) return uri;
        return uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)) ? uri : null;
    }

    /// <summary>Lets a test (or the website's screenshots) say what the system is, instead of this computer.</summary>
    internal Func<ClientInfo>? ClientOverride { get; set; }

    /// <summary>The app version, system and processor that go in every report. Nothing that names the player.</summary>
    public ClientInfo Client() => ClientOverride?.Invoke() ?? new()
    {
        AppVersion = UpdateService.CurrentVersion,
        Os = Fit(RuntimeInformation.OSDescription, ReportLimits.Os) ?? "",
        Architecture = RuntimeInformation.OSArchitecture.ToString(),
    };

    internal Redactor CreateRedactor() => new(
        _settings.ServerUrl,
        [_settings.GetSecret()],
        _knownNames().Append(_settings.Username).Append(_settings.ServerUser).Append(_settings.Gamertag),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.UserName,
        Environment.MachineName);

    // ---- building reports (cleaned, and cut to the limits the service enforces)

    public ErrorReport NewError(string title, string message, string? details, string? platform, string? emulator, string? note = null)
    {
        Redactor redact = CreateRedactor();
        return new ErrorReport
        {
            Client = Client(),
            Title = Fit(redact.Clean(title), ReportLimits.Title) ?? "A problem",
            Message = Fit(redact.Clean(message), ReportLimits.Message) ?? "(no message)",
            Details = Tail(redact.Clean(details), ReportLimits.Details),
            Platform = Fit(platform, ReportLimits.Name),
            Emulator = Fit(emulator, ReportLimits.Name),
            Note = Fit(redact.Clean(note), ReportLimits.Note),
        };
    }

    public FeedbackReport NewFeedback(int? rating, string message, string? contact)
    {
        Redactor redact = CreateRedactor();
        return new FeedbackReport
        {
            Client = Client(),
            Rating = rating is >= 1 and <= 5 ? rating : null,
            Message = Fit(redact.Clean(message), ReportLimits.Message) ?? "",
            Contact = Fit(contact?.Trim(), ReportLimits.Contact),
        };
    }

    /// <param name="attachActivity">Include what the app has been doing recently (see <see cref="ActivityLog"/>).</param>
    public IssueReport NewIssue(string title, string description, string? steps, bool attachActivity, string? contact)
    {
        Redactor redact = CreateRedactor();
        return new IssueReport
        {
            Client = Client(),
            Title = Fit(redact.Clean(title), ReportLimits.Title) ?? "A problem",
            Description = Fit(redact.Clean(description), ReportLimits.Description) ?? "",
            StepsToReproduce = Fit(redact.Clean(steps), ReportLimits.Steps),
            Details = attachActivity ? Tail(redact.Clean(string.Join('\n', _activity.Recent())), ReportLimits.Details) : null,
            Contact = Fit(contact?.Trim(), ReportLimits.Contact),
        };
    }

    /// <summary>
    /// A problem report made with the reporting wizard: where it is (the area, and the platform and emulator when they apply), a
    /// short title, the steps to repeat it, and the attachments the player agreed to. Everything is cleaned of what is personal and
    /// cut to the limits the service enforces.
    /// </summary>
    public IssueReport NewProblem(string area, string? platform, string? emulator, string title, string? steps, string? contact, IReadOnlyList<ReportSection> attachments)
    {
        Redactor redact = CreateRedactor();
        string where = string.Join(" · ", new[] { area, emulator, platform }.Where(s => !string.IsNullOrWhiteSpace(s)));
        string details = string.Join("\n\n", attachments
            .Select(s => (s.Heading, Text: Tail(redact.Clean(s.Text), s.MaxChars)))
            .Where(s => s.Text is not null)
            .Select(s => $"== {s.Heading} ==\n{s.Text}"));
        return new IssueReport
        {
            Client = Client(),
            Title = Fit(redact.Clean(title), ReportLimits.Title) ?? "A problem",
            Description = $"Problem area: {where}",
            StepsToReproduce = Fit(redact.Clean(steps), ReportLimits.Steps),
            Area = Fit(area, ReportLimits.Name),
            Platform = Fit(platform, ReportLimits.Name),
            Emulator = Fit(emulator, ReportLimits.Name),
            Details = Tail(details, ReportLimits.Details),
            Contact = Fit(contact?.Trim(), ReportLimits.Contact),
        };
    }

    /// <summary>
    /// A report about a controller: what the player says is wrong with it, and what the test saw (the device's name and UID, and every
    /// button, axis and hat that was or was not seen). It is sent as a problem report, with the test as the details.
    /// </summary>
    public IssueReport NewControllerIssue(string deviceName, string vendorProduct, string description, string testText, string? contact)
    {
        Redactor redact = CreateRedactor();
        return new IssueReport
        {
            Client = Client(),
            Title = Fit(redact.Clean($"Controller: {deviceName} ({vendorProduct})"), ReportLimits.Title) ?? "Controller problem",
            Description = Fit(redact.Clean(description), ReportLimits.Description) ?? "",
            Details = Tail(redact.Clean(testText), ReportLimits.Details),
            Contact = Fit(contact?.Trim(), ReportLimits.Contact),
        };
    }

    internal static string? Fit(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }

    /// <summary>The end of a long text (the end of a log matters most).</summary>
    internal static string? Tail(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        return text.Length <= max ? text : "…" + text[^(max - 1)..];
    }

    // ---- sending

    public Task<ReportResult> SendAsync(ErrorReport report, CancellationToken ct = default) =>
        PostAsync("api/reports/errors", report, ReportJson.Default.ErrorReport, ct);

    public Task<ReportResult> SendAsync(FeedbackReport report, CancellationToken ct = default) =>
        PostAsync("api/reports/feedback", report, ReportJson.Default.FeedbackReport, ct);

    public Task<ReportResult> SendAsync(IssueReport report, CancellationToken ct = default) =>
        PostAsync("api/reports/issues", report, ReportJson.Default.IssueReport, ct);

    private async Task<ReportResult> PostAsync<T>(string path, T report, JsonTypeInfo<T> type, CancellationToken ct)
    {
        if (BaseUrl is not { } baseUrl) return ReportResult.Failed("Reporting isn't set up in this copy of the app.");
        try
        {
            using (HttpResponseMessage response = await _http.PostAsJsonAsync(new Uri(baseUrl, path), report, type, ct))
            {
                switch (response.StatusCode)
                {
                    case HttpStatusCode.Created:
                        ReportReceipt? receipt = await ReadAsync(response, ReportJson.Default.ReportReceipt, ct);
                        return ReportResult.Sent(receipt?.ReferenceText);
                    case HttpStatusCode.TooManyRequests:
                        return ReportResult.Failed("You have sent a few reports just now. Please try again in a few minutes.");
                    case HttpStatusCode.BadRequest:
                        ReportProblem? problem = await ReadAsync(response, ReportJson.Default.ReportProblem, ct);
                        KeyValuePair<string, string[]>? first = problem?.Errors.FirstOrDefault();
                        return ReportResult.Failed(first is { Value.Length: > 0 }
                            ? $"The service did not accept the report ({first.Value.Key}: {first.Value.Value[0]})."
                            : "The service did not accept the report.");
                    case HttpStatusCode.RequestEntityTooLarge:
                        return ReportResult.Failed("The report is too big to send.");
                    default:
                        return ReportResult.Failed($"The reporting service had a problem (error {(int)response.StatusCode}). Please try again later.");
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return ReportResult.Failed("The reporting service can't be reached right now. Check your internet connection and try again.");
        }
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type, CancellationToken ct)
    {
        try { return await response.Content.ReadFromJsonAsync(type, ct); }
        catch (System.Text.Json.JsonException) { return default; }
    }
}
