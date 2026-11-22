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
