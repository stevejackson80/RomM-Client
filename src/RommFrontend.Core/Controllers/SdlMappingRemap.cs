namespace RommFrontend.Core.Controllers;

/// <summary>
/// Moves a pad's controls by rewriting SDL's mapping line for it (<c>guid,name,a:b0,b:b1,...</c>). An emulator that reads pads through
/// SDL's gamepad layer and is given the rewritten line (the <c>SDL_GAMECONTROLLERCONFIG</c> variable) sees the player's choices: its
/// "A" then comes from whichever raw button the player put on it. The raw numbers are the pad's own, so nothing needs to be known about it.
/// </summary>
public static class SdlMappingRemap
{
    /// <summary>The name SDL's mapping line gives a gamepad control (a stick direction is its axis).</summary>
    public static string Input(this PadControl c) => c switch
    {
        PadControl.South => "a", PadControl.East => "b", PadControl.West => "x", PadControl.North => "y",
        PadControl.Back => "back", PadControl.Guide => "guide", PadControl.Start => "start",
        PadControl.LeftStick => "leftstick", PadControl.RightStick => "rightstick",
        PadControl.LeftShoulder => "leftshoulder", PadControl.RightShoulder => "rightshoulder",
        PadControl.DPadUp => "dpup", PadControl.DPadDown => "dpdown", PadControl.DPadLeft => "dpleft", PadControl.DPadRight => "dpright",
        PadControl.LeftTrigger => "lefttrigger", PadControl.RightTrigger => "righttrigger",
        PadControl.LeftStickUp or PadControl.LeftStickDown => "lefty", PadControl.LeftStickLeft or PadControl.LeftStickRight => "leftx",
        PadControl.RightStickUp or PadControl.RightStickDown => "righty", PadControl.RightStickLeft or PadControl.RightStickRight => "rightx",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    /// <summary>
    /// The mapping line with each output (a gamepad control SDL reports, such as "a" or "leftx") taken from another input of the same
    /// pad. Returns null when the pad has no mapping line, or nothing would change.
    /// </summary>
    /// <param name="outputs">Output name to the input name it should now come from.</param>
    public static string? Build(string mapping, IReadOnlyDictionary<string, string> outputs)
    {
        List<string> parts = mapping.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count < 3) return null;
        Dictionary<string, string> values = new();
        foreach (string? part in parts.Skip(2))
            if (part.IndexOf(':') is int at and > 0) values[part[..at]] = part[(at + 1)..];

        bool changed = false;
        Dictionary<string, string> result = new(values);
        foreach ((string? output, string? input) in outputs)
        {
            if (output == input || !values.TryGetValue(input, out string? source)) continue;
            if (result.TryGetValue(output, out string? current) && current == source) continue;
            result[output] = source;
            changed = true;
        }
        if (!changed) return null;

        // The pad's own entries first, in their order, then any new ones; "crc" and "platform" last, as SDL writes them.
        IEnumerable<string> order = parts.Skip(2).Select(p => p.IndexOf(':') is int i and > 0 ? p[..i] : p)
            .Where(k => k is not ("crc" or "platform")).Concat(result.Keys).Distinct().Where(k => k is not ("crc" or "platform"));
        List<string> line = new() { parts[0], parts[1] };
        line.AddRange(order.Where(result.ContainsKey).Select(k => $"{k}:{result[k]}"));
        if (values.TryGetValue("platform", out string? platform)) line.Add("platform:" + platform);
        return string.Join(',', line) + ",";
    }
}
