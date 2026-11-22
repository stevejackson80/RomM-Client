using RommClient.Api.Data;
using RommClient.Contracts;

namespace RommClient.Api.Reports;

/// <summary>Checks what a player sent against <see cref="ReportLimits"/> and turns it into a <see cref="Report"/> to store.</summary>
public sealed class ReportMapper(TimeProvider clock)
{
    /// <summary>The checked report, or the problems with it by field name.</summary>
    public sealed record Result(Report? Report, IReadOnlyDictionary<string, string[]> Errors)
    {
        public bool Ok => Report is not null;
    }

    public Result Map(ErrorReport? body)
    {
        Errors errors = new();
        if (body is null) return errors.Missing();

        Report report = Start(ReportKind.Error, body.Client, errors);
        report.Title = errors.Required("title", body.Title, ReportLimits.Title);
        report.Message = errors.Required("message", body.Message, ReportLimits.Message) ?? "";
        report.Details = ReportText.Tail(body.Details, ReportLimits.Details);
        report.Platform = errors.Optional("platform", body.Platform, ReportLimits.Name);
        report.Emulator = errors.Optional("emulator", body.Emulator, ReportLimits.Name);
        report.Note = errors.Optional("note", body.Note, ReportLimits.Note);
        return errors.Finish(report);
    }

    public Result Map(FeedbackReport? body)
    {
        Errors errors = new();
        if (body is null) return errors.Missing();

        Report report = Start(ReportKind.Feedback, body.Client, errors);
        report.Message = errors.Required("message", body.Message, ReportLimits.Message) ?? "";
        if (body.Rating is { } rating)
        {
            if (rating is < 1 or > 5) errors.Add("rating", "The rating is from 1 to 5.");
            else report.Rating = rating;
        }
        report.Contact = errors.Contact(body.Contact);
        return errors.Finish(report);
    }

    public Result Map(IssueReport? body)
    {
        Errors errors = new();
        if (body is null) return errors.Missing();

        Report report = Start(ReportKind.Issue, body.Client, errors);
        report.Title = errors.Required("title", body.Title, ReportLimits.Title);
        report.Message = errors.Required("description", body.Description, ReportLimits.Description) ?? "";
        report.Steps = errors.Optional("stepsToReproduce", body.StepsToReproduce, ReportLimits.Steps);
        report.Area = errors.Optional("area", body.Area, ReportLimits.Name);
        report.Platform = errors.Optional("platform", body.Platform, ReportLimits.Name);
        report.Emulator = errors.Optional("emulator", body.Emulator, ReportLimits.Name);
        report.Details = ReportText.Tail(body.Details, ReportLimits.Details);
        report.Contact = errors.Contact(body.Contact);
        report.Forward = ForwardStatus.Pending;   // an issue is also opened on GitHub
        return errors.Finish(report);
    }

    private Report Start(ReportKind kind, ClientInfo? client, Errors errors)
    {
        client ??= new ClientInfo();
        return new Report
        {
            Id = Guid.NewGuid(),
            Reference = ReportReference.New(),
            Kind = kind,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            AppVersion = errors.Required("client.appVersion", client.AppVersion, ReportLimits.AppVersion) ?? "",
            Os = errors.Optional("client.os", client.Os, ReportLimits.Os) ?? "",
            Architecture = errors.Optional("client.architecture", client.Architecture, ReportLimits.Architecture) ?? "",
            Forward = ForwardStatus.NotApplicable,
        };
    }

    /// <summary>The problems found in one report, kept by field name so they can be returned together.</summary>
    private sealed class Errors
    {
        private readonly Dictionary<string, List<string>> _errors = new();

        public void Add(string field, string message)
        {
            if (!_errors.TryGetValue(field, out List<string>? list)) _errors[field] = list = [];
            list.Add(message);
        }

        public string? Required(string field, string? value, int max)
        {
            string? text = ReportText.Clean(value);
            if (text is null) { Add(field, "This is needed."); return null; }
            if (text.Length > max) { Add(field, $"This is too long (at most {max} characters)."); return null; }
            return text;
        }

        public string? Optional(string field, string? value, int max)
        {
            string? text = ReportText.Clean(value);
            if (text is not null && text.Length > max) { Add(field, $"This is too long (at most {max} characters)."); return null; }
            return text;
        }

        public string? Contact(string? value)
        {
            string? text = Optional("contact", value, ReportLimits.Contact);
            if (text is not null && !ReportText.LooksLikeEmail(text)) { Add("contact", "That doesn't look like an email address."); return null; }
            return text;
        }

        public Result Missing() { Add("body", "Send the report as JSON."); return new Result(null, Frozen()); }

        public Result Finish(Report report) => _errors.Count == 0 ? new Result(report, Frozen()) : new Result(null, Frozen());

        private IReadOnlyDictionary<string, string[]> Frozen() => _errors.ToDictionary(e => e.Key, e => e.Value.ToArray());
    }
}
