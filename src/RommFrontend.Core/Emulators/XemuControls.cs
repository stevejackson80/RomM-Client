using System.Text;
using System.Text.RegularExpressions;
using RommFrontend.Core.Controllers;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Controls for xemu, which keeps a mapping for each pad in <c>xemu.toml</c>, keyed by the pad's SDL GUID: for each Xbox button the
/// number of the SDL gamepad button that feeds it, for each axis the number of the SDL axis (not changed here: xemu can't move a stick or
/// a trigger to another one in a way worth offering) and whether the axis is inverted (the controller screen's switches). A pad with no
/// entry, or an entry with no mapping, uses SDL's layout, which is what the player gets until they change something.
///
/// xemu writes the mappings as one inline array in the <c>[input]</c> table, and only the values that differ from its defaults:
/// <code>
/// [input]
/// gamepad_mappings = [
///     { gamepad_id = '0300...', controller_mapping = { back = 6, start = 4 } },
///     { gamepad_id = '0500...' }
///     ]
/// </code>
/// That is the form edited here (an entry for another pad is kept exactly as it is).
///
/// xemu also binds a pad to a port by itself ("auto bind"), which gave a port to every pad connected. That is switched off and port 1 is
/// bound to the pad the player is using, so only that pad plays.
/// </summary>
public static partial class XemuControls
{
    /// <summary>What an earlier version of the app wrote: an array of tables, which xemu reads but then rewrites as the inline array.</summary>
    private const string LegacyHeader = "[[input.gamepad_mappings]]";

    /// <summary>The slot of the Xbox controller (see <see cref="PlatformControllers"/>), the xemu button it is, and the control it is on by default.</summary>
    internal static readonly (string Slot, string Key, PadControl Standard)[] Buttons =
    [
        ("xa", "a", PadControl.South), ("xb", "b", PadControl.East), ("xx", "x", PadControl.West), ("xy", "y", PadControl.North),
        ("back", "back", PadControl.Back), ("guide", "guide", PadControl.Guide), ("start", "start", PadControl.Start),
        ("lsc", "lstick_btn", PadControl.LeftStick), ("rsc", "rstick_btn", PadControl.RightStick),
        ("lb", "lshoulder", PadControl.LeftShoulder), ("rb", "rshoulder", PadControl.RightShoulder),
        ("up", "dpad_up", PadControl.DPadUp), ("down", "dpad_down", PadControl.DPadDown), ("left", "dpad_left", PadControl.DPadLeft), ("right", "dpad_right", PadControl.DPadRight),
    ];

    /// <summary>The switch of the controller screen and the xemu setting it is.</summary>
    internal static readonly (string Toggle, string Key)[] Inversions =
    [
        ("invert_left_x", "invert_axis_left_x"), ("invert_left_y", "invert_axis_left_y"),
        ("invert_right_x", "invert_axis_right_x"), ("invert_right_y", "invert_axis_right_y"),
    ];

    /// <summary>
    /// The mapping values that differ from xemu's defaults, in the order xemu writes them: the buttons as the player chose them and the
    /// switches that are on. (The axes are never moved, so they are never in it.) Empty when the layout is the standard one.
    /// </summary>
    internal static IReadOnlyList<(string Key, string Value)> Mapping(IReadOnlyDictionary<string, PadControl> controls, IReadOnlySet<string> toggles)
    {
        List<(string, string)> map = new();
        foreach ((string? slot, string? key, PadControl standard) in Buttons)
            if (controls.TryGetValue(slot, out PadControl c) && c.SdlButton() is { } button && button != standard.SdlButton()) map.Add((key, button.ToString()));
        foreach ((string? toggle, string? key) in Inversions)
            if (toggles.Contains(toggle)) map.Add((key, "true"));
        return map;
    }

    [GeneratedRegex(@"gamepad_id\s*=\s*['""]([^'""]*)['""]")]
    private static partial Regex GamepadId();

    [GeneratedRegex(@"enable_rumble\s*=\s*(true|false)")]
    private static partial Regex Rumble();

    private static string Entry(string guid, string? rumble, IReadOnlyList<(string Key, string Value)>? mapping)
    {
        StringBuilder text = new StringBuilder("{ gamepad_id = '").Append(guid).Append('\'');
        if (rumble is not null) text.Append(", enable_rumble = ").Append(rumble);
        if (mapping is { Count: > 0 }) text.Append(", controller_mapping = { ").Append(string.Join(", ", mapping.Select(m => $"{m.Key} = {m.Value}"))).Append(" }");
        return text.Append(" }").ToString();
    }

    /// <summary>Splits the inside of an inline array into its top-level <c>{ ... }</c> entries (quotes and nested braces respected).</summary>
    private static List<string> Entries(string array)
    {
        List<string> entries = new();
        int depth = 0;
        int start = -1;
        char quote = '\0';
        for (int i = 0; i < array.Length; i++)
        {
            char c = array[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '{') { if (depth++ == 0) start = i; }
            else if (c == '}' && --depth == 0 && start >= 0) { entries.Add(array[start..(i + 1)]); start = -1; }
        }
        return entries;
    }

    /// <summary>The index of the <c>]</c> that closes the array opened at <paramref name="open"/>, or -1.</summary>
    private static int Close(string text, int open)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') quote = c;
            else if (c == '[') depth++;
            else if (c == ']' && --depth == 0) return i;
        }
        return -1;
    }

    /// <summary>
    /// The xemu.toml text with this pad's entry in <c>input.gamepad_mappings</c> holding <paramref name="mapping"/> (an entry with no
    /// mapping when it is null or empty: the standard layout). Other pads' entries are kept as they are, and so is this pad's rumble setting.
    /// </summary>
    internal static string Edit(string toml, string guid, IReadOnlyList<(string Key, string Value)>? mapping)
    {
        List<string> lines = toml.Replace("\r\n", "\n").Split('\n').ToList();

        // An array of tables from an earlier version of the app can't sit beside the inline array (TOML has one value for a key): fold
        // each into an entry, and drop the tables.
        List<string> entries = new();
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Trim() != LegacyHeader) continue;
            int end = i + 1;
            while (end < lines.Count && !(lines[end].TrimStart().StartsWith('[') && !lines[end].TrimStart().StartsWith("[input.gamepad_mappings.", StringComparison.Ordinal))) end++;
            string block = string.Join('\n', lines.Skip(i).Take(end - i));
            if (GamepadId().Match(block) is { Success: true } id) entries.Add(Entry(id.Groups[1].Value, Rumble().Match(block) is { Success: true } r ? r.Groups[1].Value : null, null));
            lines.RemoveRange(i, end - i);
            i--;
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);

        // The inline array in [input]: its lines, so it can be replaced where it is.
        int section = lines.FindIndex(l => l.Trim() == "[input]");
        int sectionEnd = section < 0 ? -1 : lines.FindIndex(section + 1, l => l.TrimStart().StartsWith('[')) is int e and >= 0 ? e : lines.Count;
        int first = -1;
        int last = -1;
        if (section >= 0)
            for (int i = section + 1; i < sectionEnd; i++)
            {
                string line = lines[i].TrimStart();
                if (!line.StartsWith("gamepad_mappings", StringComparison.Ordinal) || !line.Contains('=')) continue;
                string joined = string.Join('\n', lines.Skip(i));
                int open = joined.IndexOf('[', joined.IndexOf('='));
                int close = open < 0 ? -1 : Close(joined, open);
                if (close < 0) break;
                entries.InsertRange(0, Entries(joined[open..(close + 1)]));
                first = i;
                last = i + joined[..(close + 1)].Count(ch => ch == '\n');
                break;
            }

        string? rumble = null;
        int index = entries.FindIndex(en => GamepadId().Match(en) is { Success: true } m && string.Equals(m.Groups[1].Value, guid, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            rumble = Rumble().Match(entries[index]) is { Success: true } r ? r.Groups[1].Value : null;
            entries.RemoveAt(index);
        }
        // This pad's entry stays (with no mapping when the layout is the standard one) so the pad is still known to xemu.
        if (index >= 0 || mapping is { Count: > 0 }) entries.Insert(Math.Max(index, 0), Entry(guid, rumble, mapping));

        string[] array = entries.Count == 0
            ? Array.Empty<string>()
            : new[] { "gamepad_mappings = [" }.Concat(entries.Select((en, i) => "    " + en + (i < entries.Count - 1 ? "," : ""))).Append("    ]").ToArray();

        if (first >= 0) { lines.RemoveRange(first, last - first + 1); lines.InsertRange(first, array); }
        else if (array.Length > 0)
        {
            if (section >= 0)
            {
                int at = sectionEnd;
                while (at > section + 1 && string.IsNullOrWhiteSpace(lines[at - 1])) at--;
                lines.InsertRange(at, array);
            }
            else
            {
                if (lines.Count > 0) lines.Add("");
                lines.Add("[input]");
                lines.AddRange(array);
            }
        }
        return string.Join('\n', lines) + "\n";
    }

    /// <summary>Binds port 1 to the pad in use and turns auto bind off, so no other pad is given a port.</summary>
    internal static void BindOnly(IniFile toml, string guid)
    {
        toml.Set("input", "auto_bind", "false");
        toml.Set("input.bindings", "port1", $"\"{guid}\"");
        foreach (string? port in new[] { "port2", "port3", "port4" }) toml.Set("input.bindings", port, "\"\"");
    }

    /// <summary>Binds only the pad in use and writes its mapping from the controller screen (the standard layout when nothing is changed).</summary>
    public static void Apply(LaunchContext ctx)
    {
        if (ctx.Gamepad is not { Guid.Length: > 0 } pad) return;
        string file = Path.Combine(ctx.InstallDir, "xemu.toml");

        IniFile toml = new(file);
        BindOnly(toml, pad.Guid);
        toml.Save();

        string text = File.ReadAllText(file);
        // The controller screen is the source of truth for this pad: its entry is rewritten every launch to match it, so a swap that has
        // been undone is undone in the file too (whatever the app did or did not remember), and one made by hand in xemu is replaced.
        string edited = Edit(text, pad.Guid, Mapping(ctx.Controls, ctx.Toggles));
        File.WriteAllText(file, edited, new UTF8Encoding(false));
    }
}
