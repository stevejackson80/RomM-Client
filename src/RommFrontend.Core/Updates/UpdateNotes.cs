using System.Text;
using System.Text.RegularExpressions;

namespace RommFrontend.Core.Updates;

/// <summary>Turns a release's markdown notes into the short plain text the update question can show.</summary>
public static class UpdateNotes
{
    public static string Summarize(string? markdown, int maxLines = 12, int maxChars = 900)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";
        var lines = new List<string>();
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) { if (lines.Count > 0 && lines[^1].Length > 0) lines.Add(""); continue; }
            if (line.StartsWith('|') || line.StartsWith("---") || line.StartsWith("```")) continue;   // tables, rules, code fences
            line = Regex.Replace(line, @"^#{1,6}\s*", "");                         // headings
            line = Regex.Replace(line, @"^[-*]\s+", "• ");                    // bullets
            line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]*\)", "$1");            // links keep their text
            line = line.Replace("**", "").Replace("__", "").Replace("`", "");
            if (line.Length > 0) lines.Add(line);
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);

        var text = new StringBuilder();
        var shown = 0;
        foreach (var l in lines)
        {
            if (shown >= maxLines || text.Length + l.Length > maxChars) { text.Append('\n').Append('…'); break; }
            if (text.Length > 0) text.Append('\n');
            text.Append(l);
            shown++;
        }
        return text.ToString();
    }
}
