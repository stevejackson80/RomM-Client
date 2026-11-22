using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>Patches a flat <c>key = "value"</c> file (RetroArch's retroarch.cfg), preserving everything else.</summary>
public sealed class FlatCfg
{
    private readonly List<string> _lines;
    private readonly string _path;

    public FlatCfg(string path)
    {
        _path = path;
        _lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new();
    }

    public void Set(string key, string value)
    {
        string line = $"{key} = \"{value}\"";
        int i = _lines.FindIndex(l => l.StartsWith(key + " ", StringComparison.Ordinal) || l.StartsWith(key + "=", StringComparison.Ordinal));
        if (i >= 0) _lines[i] = line; else _lines.Add(line);
    }

    /// <summary>Takes out every setting whose name starts with <paramref name="prefix"/> (what an earlier launch wrote that is no longer wanted).</summary>
    public void RemoveStartingWith(string prefix) => _lines.RemoveAll(l => l.StartsWith(prefix, StringComparison.Ordinal));

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllLines(_path, _lines, new UTF8Encoding(false));
    }
}

/// <summary>Patches a sectioned INI (<c>[Section]</c> / <c>Key = Value</c>), preserving everything else.</summary>
public sealed class IniFile
{
    private readonly List<string> _lines;
    private readonly string _path;

    public IniFile(string path)
    {
        _path = path;
        _lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new();
    }

    /// <summary>Drops a trailing <c># comment</c> (introduced by a space or tab) but keeps a # inside quotes.</summary>
    private static string StripComment(string v)
    {
        char quote = default;
        for (int i = 0; i < v.Length; i++)
        {
            char c = v[i];
            if (quote != default) { if (c == quote) quote = default; }
            else if (c == '"' || c == (char)39) quote = c;
            else if (c == '#') return v[..i];
        }
        return v;
    }

    /// <summary>True when any line for this key in the section has a value starting with <paramref name="prefix"/>.</summary>
    public bool HasValue(string section, string key, string prefix)
    {
        int s = _lines.FindIndex(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));
        if (s < 0) return false;
        for (int i = s + 1; i < _lines.Count && !_lines[i].TrimStart().StartsWith('['); i++)
        {
            string[] t = _lines[i].Split('=', 2);
            if (t.Length == 2 && t[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase) && t[1].Trim().StartsWith(prefix, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>Removes every line for a key in the section (so the program that reads the file falls back to its own default for it).</summary>
    public void Remove(string section, string key)
    {
        int s = _lines.FindIndex(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));
        if (s < 0) return;
        int end = s + 1;
        while (end < _lines.Count && !_lines[end].TrimStart().StartsWith('[')) end++;
        for (int i = end - 1; i > s; i--)
        {
            string[] t = _lines[i].Split('=', 2);
            if (t.Length == 2 && t[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) _lines.RemoveAt(i);
        }
    }

    /// <summary>Removes every line for a key in the section whose value starts with <paramref name="prefix"/> (the other lines for the key stay).</summary>
    public void RemoveValues(string section, string key, string prefix)
    {
        int s = _lines.FindIndex(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));
        if (s < 0) return;
        int end = s + 1;
        while (end < _lines.Count && !_lines[end].TrimStart().StartsWith('[')) end++;
        for (int i = end - 1; i > s; i--)
        {
            string[] t = _lines[i].Split('=', 2);
            if (t.Length == 2 && t[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase) && t[1].Trim().StartsWith(prefix, StringComparison.Ordinal)) _lines.RemoveAt(i);
        }
    }

    /// <summary>Adds another line for a key that may repeat (an input with several bindings), after any it already has.</summary>
    public void Append(string section, string key, string value)
    {
        string header = $"[{section}]";
        int s = _lines.FindIndex(l => l.Trim().Equals(header, StringComparison.OrdinalIgnoreCase));
        if (s < 0) { Set(section, key, value); return; }
        int end = s + 1;
        while (end < _lines.Count && !_lines[end].TrimStart().StartsWith('[')) end++;
        while (end > s + 1 && string.IsNullOrWhiteSpace(_lines[end - 1])) end--;   // keep it with the section, not the blank line after it
        _lines.Insert(end, $"{key} = {value}");
    }

    /// <summary>The current value of a key, or null when it is not set.</summary>
    public string? Get(string section, string key)
    {
        string header = $"[{section}]";
        int s = _lines.FindIndex(l => l.Trim().Equals(header, StringComparison.OrdinalIgnoreCase));
        if (s < 0) return null;
        for (int i = s + 1; i < _lines.Count && !_lines[i].TrimStart().StartsWith('['); i++)
        {
            string[] t = _lines[i].Split('=', 2);
            if (t.Length == 2 && t[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return StripComment(t[1]).Trim();
            }
        }
        return null;
    }

    public void Set(string section, string key, string value)
    {
        string header = $"[{section}]";
        int s = _lines.FindIndex(l => l.Trim().Equals(header, StringComparison.OrdinalIgnoreCase));
        if (s < 0)
        {
            if (_lines.Count > 0 && _lines[^1].Length > 0) _lines.Add("");
            _lines.Add(header);
            _lines.Add($"{key} = {value}");
            return;
        }
        int end = s + 1;
        while (end < _lines.Count && !_lines[end].TrimStart().StartsWith('[')) end++;
        for (int i = s + 1; i < end; i++)
        {
            string[] t = _lines[i].Split('=', 2);
            if (t.Length == 2 && t[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                _lines[i] = $"{key} = {value}";
                return;
            }
        }
        _lines.Insert(end, $"{key} = {value}");
    }

    /// <summary>Takes out every setting whose name starts with <paramref name="prefix"/> (what an earlier launch wrote that is no longer wanted).</summary>
    public void RemoveStartingWith(string prefix) => _lines.RemoveAll(l => l.StartsWith(prefix, StringComparison.Ordinal));

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllLines(_path, _lines, new UTF8Encoding(false));
    }
}
