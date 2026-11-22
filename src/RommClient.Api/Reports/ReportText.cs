using System.Text;

namespace RommClient.Api.Reports;

/// <summary>Cleans what arrives in a report before it is checked and stored: it is only ever shown as plain text.</summary>
public static class ReportText
{
    /// <summary>
    /// The text with line endings made "\n", control characters (other than new lines and tabs) removed and the ends trimmed.
    /// Null or blank becomes null.
    /// </summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        StringBuilder sb = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r') { if (i + 1 < text.Length && text[i + 1] == '\n') continue; c = '\n'; }
            if (c is '\n' or '\t' || !char.IsControl(c)) sb.Append(c);
        }
        string cleaned = sb.ToString().Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>The last <paramref name="max"/> characters (the end of a log is the part that matters), with a note that it was cut.</summary>
    public static string? Tail(string? text, int max)
    {
        string? cleaned = Clean(text);
        if (cleaned is null || cleaned.Length <= max) return cleaned;
        return "…(earlier lines left out)\n" + cleaned[^max..];
    }

    /// <summary>True for something shaped like an email address (a check for typing slips, not proof that it works).</summary>
    public static bool LooksLikeEmail(string text)
    {
        int at = text.IndexOf('@');
        return at > 0 && at == text.LastIndexOf('@') && !text.Any(char.IsWhiteSpace) && text.IndexOf('.', at) > at + 1 && !text.EndsWith('.');
    }
}
