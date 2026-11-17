using System.Text;
using System.Text.RegularExpressions;
using RommClient.Api.Data;

namespace RommClient.Api.GitHub;

/// <summary>
/// Writes the GitHub issue for an issue report. Everything the player typed is untrusted text: it is shown as it was written
/// but cannot @-mention anyone, link to other issues, or add markup (and the player's contact address is left out).
/// </summary>
public static partial class IssueBody
{
    public const int MaxTitle = 120;

    public static string Title(Report report) => "[Client] " + Single(report.Title ?? "Reported problem", MaxTitle);

    public static string Build(Report report)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Reported from the RomM Client app, version **{Safe(report.AppVersion)}** on {Safe(report.Os)} ({Safe(report.Architecture)}).");
        sb.AppendLine();
        sb.AppendLine($"Report reference: `{report.Reference ?? report.Id.ToString()}`");
        if (!string.IsNullOrWhiteSpace(report.Area) || !string.IsNullOrWhiteSpace(report.Emulator) || !string.IsNullOrWhiteSpace(report.Platform))
        {
            sb.AppendLine();
            if (!string.IsNullOrWhiteSpace(report.Area)) sb.AppendLine($"- Area: {Safe(report.Area)}");
            if (!string.IsNullOrWhiteSpace(report.Emulator)) sb.AppendLine($"- Emulator: {Safe(report.Emulator)}");
            if (!string.IsNullOrWhiteSpace(report.Platform)) sb.AppendLine($"- Platform: {Safe(report.Platform)}");
        }
        sb.AppendLine();
        sb.AppendLine("## Description");
        sb.AppendLine();
        sb.AppendLine(Safe(report.Message));

        if (!string.IsNullOrWhiteSpace(report.Steps))
        {
            sb.AppendLine();
            sb.AppendLine("## Steps to reproduce");
            sb.AppendLine();
            sb.AppendLine(Safe(report.Steps));
        }

        if (!string.IsNullOrWhiteSpace(report.Details))
        {
            sb.AppendLine();
            sb.AppendLine("<details><summary>Logs and details sent with the report</summary>");
            sb.AppendLine();
            sb.AppendLine(Fenced(report.Details));
            sb.AppendLine();
            sb.AppendLine("</details>");
        }
        return sb.ToString();
    }

    /// <summary>Text as plain text: no @-mentions, no "#123" issue links, no HTML.</summary>
    internal static string Safe(string text)
    {
        var escaped = text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        escaped = Mention().Replace(escaped, "@​");     // a zero-width space after the @ stops GitHub treating it as a mention
        escaped = IssueLink().Replace(escaped, "#​$1");   // and after the # in "#123"
        return escaped;
    }

    private static string Single(string text, int max)
    {
        var line = Safe(text.ReplaceLineEndings(" ")).Trim();
        return line.Length <= max ? line : line[..(max - 1)] + "…";
    }

    /// <summary>The text in a code block whose fence is longer than any run of backticks inside it, so it cannot break out.</summary>
    internal static string Fenced(string text)
    {
        var longest = 0;
        var run = 0;
        foreach (var c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        var fence = new string('`', Math.Max(3, longest + 1));
        return $"{fence}text\n{text}\n{fence}";
    }

    [GeneratedRegex("@(?=\\w)")]
    private static partial Regex Mention();

    [GeneratedRegex("#(\\d+)")]
    private static partial Regex IssueLink();
}
