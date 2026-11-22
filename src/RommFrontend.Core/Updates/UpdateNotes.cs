using System.Text;
using System.Text.RegularExpressions;

namespace RommFrontend.Core.Updates;

/// <summary>What a line of a release's notes is, so it can be laid out with the right spacing.</summary>
public enum NoteKind { Heading, Subheading, Paragraph, Bullet, SubBullet, Row }

/// <summary>One piece of a release's notes with its markdown symbols removed.</summary>
public sealed record NoteBlock(NoteKind Kind, string Text);

/// <summary>Turns a release's markdown notes into plain text, either as structured blocks (to show in full) or a short summary.</summary>
public static class UpdateNotes
{
    private static string Clean(string line) =>
        Regex.Replace(line, @"\[([^\]]+)\]\([^)]*\)", "$1")        // links keep their text
             .Replace("**", "").Replace("__", "").Replace("`", "").Trim();

    /// <summary>
    /// The whole of the notes as blocks: headings, paragraphs, bullets (and bullets under bullets) and table rows (cells joined
    /// with a dash). Blank lines, rules, code fences and a table's separator line are dropped; the spacing between blocks is
    /// the job of whoever lays them out, from their kinds.
    /// </summary>
    public static IReadOnlyList<NoteBlock> Blocks(string? markdown)
    {
        List<NoteBlock> blocks = new();
        if (string.IsNullOrWhiteSpace(markdown)) return blocks;
        foreach (string raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("---") || trimmed.StartsWith("```")) continue;

            if (trimmed.StartsWith('|'))
            {
                List<string> cells = trimmed.Trim('|').Split('|').Select(c => Clean(c)).ToList();
                if (cells.All(c => c.Length == 0 || c.All(ch => ch is '-' or ':' or ' '))) continue;   // the |---|---| line
                blocks.Add(new(NoteKind.Row, string.Join("  \u2014  ", cells.Where(c => c.Length > 0))));
                continue;
            }
            Match heading = Regex.Match(trimmed, @"^(#{1,6})\s*(.*)$");
            if (heading.Success)
            {
                blocks.Add(new(heading.Groups[1].Length <= 2 ? NoteKind.Heading : NoteKind.Subheading, Clean(heading.Groups[2].Value)));
                continue;
            }
            Match bullet = Regex.Match(line, @"^(\s*)[-*]\s+(.*)$");
            if (bullet.Success)
            {
                blocks.Add(new(bullet.Groups[1].Length >= 2 ? NoteKind.SubBullet : NoteKind.Bullet, Clean(bullet.Groups[2].Value)));
                continue;
            }
            blocks.Add(new(NoteKind.Paragraph, Clean(trimmed)));
        }
        return blocks;
    }

    public static string Summarize(string? markdown, int maxLines = 12, int maxChars = 900)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";
        List<string> lines = new();
        foreach (string raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) { if (lines.Count > 0 && lines[^1].Length > 0) lines.Add(""); continue; }
            if (line.StartsWith('|') || line.StartsWith("---") || line.StartsWith("```")) continue;   // tables, rules, code fences
            line = Regex.Replace(line, @"^#{1,6}\s*", "");                         // headings
            line = Regex.Replace(line, @"^[-*]\s+", "• ");                    // bullets
            line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]*\)", "$1");            // links keep their text
            line = line.Replace("**", "").Replace("__", "").Replace("`", "");
            if (line.Length > 0) lines.Add(line);
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);

        StringBuilder text = new();
        int shown = 0;
        foreach (string l in lines)
        {
            if (shown >= maxLines || text.Length + l.Length > maxChars) { text.Append('\n').Append('…'); break; }
            if (text.Length > 0) text.Append('\n');
            text.Append(l);
            shown++;
        }
        return text.ToString();
    }
}
