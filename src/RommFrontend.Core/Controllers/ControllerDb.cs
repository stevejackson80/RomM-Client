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

/// <summary>
/// SDL_GameControllerDB (gamecontrollerdb.txt, zlib licence) as a lookup: given a joystick's SDL GUID, which known pad it is and which
/// controls it has. A snapshot of the file is built in (Controllers/Data); tools/update-controller-db.ps1 refreshes it.
/// </summary>
public sealed class ControllerDb
{
    private readonly Dictionary<string, List<KnownController>> _exact = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<KnownController>> _noCrc = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<KnownController>> _noDriver = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<KnownController>> _noVersion = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<KnownController>> _usb = new(StringComparer.OrdinalIgnoreCase);

    public int Count { get; private set; }

    /// <summary>The built-in snapshot (read on first use).</summary>
    public static ControllerDb Default => _default.Value;

    private static readonly Lazy<ControllerDb> _default = new(() =>
    {
        using (Stream? stream = typeof(ControllerDb).Assembly.GetManifestResourceStream("gamecontrollerdb.txt"))
        {
            if (stream is null) return new ControllerDb();
            using (StreamReader reader = new(stream))
            {
                return Parse(reader.ReadToEnd());
            }
        }
    });

    /// <summary>The platform name the database uses for the system this is running on.</summary>
    public static string CurrentPlatform => OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "Mac OS X" : "Linux";

    public static ControllerDb Parse(string text)
    {
        ControllerDb db = new();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int first = line.IndexOf(',');
            if (first != 32) continue;
            int second = line.IndexOf(',', first + 1);
            if (second < 0) continue;
            string guid = line[..first].ToLowerInvariant();
            if (!guid.All(Uri.IsHexDigit)) continue;
            string mapping = line[(second + 1)..];
            string platform = "";
            foreach (string part in mapping.Split(',', StringSplitOptions.RemoveEmptyEntries))
                if (part.StartsWith("platform:", StringComparison.Ordinal)) platform = part["platform:".Length..].Trim();
            KnownController entry = new(guid, line[(first + 1)..second], platform, mapping, true);
            Add(db._exact, guid, entry);
            Add(db._noCrc, Zero(guid, 4, 8), entry);
            Add(db._noDriver, Zero(Zero(guid, 4, 8), 28, 32), entry);
            Add(db._noVersion, Zero(Zero(guid, 4, 8), 24, 32), entry);
            if (guid[12..16] == "0000" && guid[20..24] == "0000") Add(db._usb, guid[8..12] + guid[16..20], entry);
            db.Count++;
        }
        return db;
    }

    private static void Add(Dictionary<string, List<KnownController>> map, string key, KnownController entry)
    {
        if (!map.TryGetValue(key, out List<KnownController>? list)) map[key] = list = [];
        list.Add(entry);
    }

    private static string Zero(string guid, int from, int to) => guid[..from] + new string('0', to - from) + guid[to..];

    /// <summary>
    /// The entry for <paramref name="guid"/>: the same GUID, then the same ignoring the CRC, then ignoring the CRC, then the CRC and driver bytes, then those and the version; failing
    /// those, any pad with the same USB vendor and product (<see cref="KnownController.Exact"/> false). An entry for this system wins.
    /// </summary>
    public KnownController? Find(string guid, string? platform = null)
    {
        guid = guid.Trim().ToLowerInvariant();
        if (guid.Length != 32 || !guid.All(Uri.IsHexDigit)) return null;
        platform ??= CurrentPlatform;
        string noCrc = Zero(guid, 4, 8);
        foreach ((Dictionary<string, List<KnownController>>? map, string? key) in new[] { (_exact, guid), (_noCrc, noCrc), (_noDriver, Zero(noCrc, 28, 32)), (_noVersion, Zero(noCrc, 24, 32)) })
            if (map.TryGetValue(key, out List<KnownController>? list)) return Prefer(list, platform);
        if (_usb.TryGetValue(guid[8..12] + guid[16..20], out List<KnownController>? same) && Prefer(same, platform) is { } near)
            return near with { Exact = false };
        return null;
    }

    /// <summary>
    /// The mapping line to give SDL for a pad it does not know as a gamepad: the pad's own GUID (so SDL matches this very device), the
    /// database's name and its mapping. Null unless the database has an entry for this very device (a guess from the USB ids alone is not
    /// used: a wrong mapping would be worse than none).
    /// </summary>
    public string? SdlMappingFor(string guid, string? platform = null) =>
        Find(guid, platform) is { Exact: true } known ? $"{guid.Trim().ToLowerInvariant()},{known.Name},{known.Mapping}" : null;

    /// <summary>
    /// The name to show for a pad: the database's name when the database knows this very device (the system's name, such as "XInput
    /// Controller #1", often says little and carries a number). Otherwise the system's name.
    /// </summary>
    public static string DisplayName(string systemName, string guid) =>
        Default.Find(guid) is { Exact: true } known && known.Name.Length > 0 ? known.Name : systemName;

    private static KnownController Prefer(List<KnownController> list, string platform) =>
        list.FirstOrDefault(k => k.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase)) ?? list.FirstOrDefault(k => k.Platform.Length == 0) ?? list[0];
}
