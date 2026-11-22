namespace RommFrontend.Core.Controllers;

/// <summary>A pad the controller database knows.</summary>
/// <param name="Guid">The database's GUID for it (its CRC is usually zeroed).</param>
/// <param name="Platform">The system the entry is for (Windows, Linux, Mac OS X); empty when the entry names none.</param>
/// <param name="Mapping">The entry's mapping text (the keys after the name).</param>
/// <param name="Exact">True when the entry is for this very device (GUID matches); false when only the USB vendor and product match.</param>
public sealed record KnownController(string Guid, string Name, string Platform, string Mapping, bool Exact)
{
    private static readonly Dictionary<string, PadControl[]> Keys = new()
    {
        ["a"] = [PadControl.South], ["b"] = [PadControl.East], ["x"] = [PadControl.West], ["y"] = [PadControl.North],
        ["back"] = [PadControl.Back], ["guide"] = [PadControl.Guide], ["start"] = [PadControl.Start],
        ["leftstick"] = [PadControl.LeftStick], ["rightstick"] = [PadControl.RightStick],
        ["leftshoulder"] = [PadControl.LeftShoulder], ["rightshoulder"] = [PadControl.RightShoulder],
        ["dpup"] = [PadControl.DPadUp], ["dpdown"] = [PadControl.DPadDown], ["dpleft"] = [PadControl.DPadLeft], ["dpright"] = [PadControl.DPadRight],
        ["lefttrigger"] = [PadControl.LeftTrigger], ["righttrigger"] = [PadControl.RightTrigger],
        ["leftx"] = [PadControl.LeftStickLeft, PadControl.LeftStickRight], ["lefty"] = [PadControl.LeftStickUp, PadControl.LeftStickDown],
        ["rightx"] = [PadControl.RightStickLeft, PadControl.RightStickRight], ["righty"] = [PadControl.RightStickUp, PadControl.RightStickDown],
    };

    private static readonly HashSet<string> Ignored = ["platform", "crc", "hint", "sdk>=", "sdk<="];

    /// <summary>The names of the entry's keys (a, b, leftx, misc1...).</summary>
    public IReadOnlyList<string> MappedKeys =>
        [.. Mapping.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(':')[0].Trim()).Where(k => k.Length > 0 && !Ignored.Contains(k))];

    /// <summary>The gamepad controls the entry says the pad has.</summary>
    public IReadOnlySet<PadControl> Controls =>
        MappedKeys.Where(Keys.ContainsKey).SelectMany(k => Keys[k]).ToHashSet();

    /// <summary>What the entry has beyond the standard controls (paddles, touchpad, share button...).</summary>
    public IReadOnlyList<string> Extras => [.. MappedKeys.Where(k => !Keys.ContainsKey(k))];
}
