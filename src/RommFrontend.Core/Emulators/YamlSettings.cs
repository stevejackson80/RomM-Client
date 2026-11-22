using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Reads and changes single values in a two-level YAML settings file (<c>Section:</c> with indented <c>Key: value</c> lines), the
/// shape RPCS3's config.yml has. Everything else in the file, comments and ordering included, is left exactly as it was, so
/// the emulator keeps its own settings; a file that does not exist yet is started with just the values that are set.
/// </summary>
public sealed class YamlSettings
{
    private readonly List<string> _lines;
    private readonly string _path;

    public YamlSettings(string path)
    {
        _path = path;
        _lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
    }

    private int FindSection(string section) => _lines.FindIndex(l => l.TrimEnd() == section + ":");

    /// <summary>The line after the last indented line of a section.</summary>
    private int EndOfSection(int start)
    {
        int end = start + 1;
        while (end < _lines.Count && (_lines[end].StartsWith("  ") || _lines[end].StartsWith('\t') || _lines[end].Length == 0)) end++;
        while (end > start + 1 && _lines[end - 1].Length == 0) end--;
        return end;
    }

    public string? Get(string section, string key)
    {
        int s = FindSection(section);
        if (s < 0) return null;
        string prefix = "  " + key + ":";
        for (int i = s + 1; i < EndOfSection(s); i++)
            if (_lines[i].StartsWith(prefix, StringComparison.Ordinal)) return _lines[i][prefix.Length..].Trim();
        return null;
    }

    public void Set(string section, string key, string value)
    {
        string line = $"  {key}: {value}";
        int s = FindSection(section);
        if (s < 0)
        {
            if (_lines.Count > 0 && _lines[^1].Length > 0) _lines.Add("");
            _lines.Add(section + ":");
            _lines.Add(line);
            return;
        }
        int end = EndOfSection(s);
        string prefix = "  " + key + ":";
        for (int i = s + 1; i < end; i++)
        {
            if (!_lines[i].StartsWith(prefix, StringComparison.Ordinal)) continue;
            _lines[i] = line;
            return;
        }
        _lines.Insert(end, line);
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllLines(_path, _lines, new UTF8Encoding(false));
    }
}
