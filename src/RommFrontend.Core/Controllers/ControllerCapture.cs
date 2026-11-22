using System.Globalization;
using System.Text;

namespace RommFrontend.Core.Controllers;

/// <summary>What a joystick is, as far as SDL can say: enough to work out what a device really is when a player reports a problem with it.</summary>
/// <param name="Name">The name the system gives it.</param>
/// <param name="Guid">SDL's identifier for it (32 hex digits): its bus, USB ids, version and name, so two different devices rarely share one.</param>
/// <param name="IsGamepad">Whether SDL has a mapping that turns its raw buttons into a standard gamepad's.</param>
/// <param name="GamepadType">What SDL thinks it is (Xbox 360, PS4, Switch Pro, standard...); empty when it is not a gamepad.</param>
/// <param name="JoystickIndex">Its place in the list of every joystick (flight sticks and virtual joysticks count).</param>
/// <param name="Mapping">SDL's mapping line for it; empty when there is none.</param>
/// <param name="Known">What the controller database says it is; null when it is not in the database.</param>
public sealed record PadDetails(
    string Name, string Guid, int VendorId, int ProductId, int ProductVersion, bool IsGamepad, string GamepadType,
    int JoystickIndex, int Buttons, int Axes, int Hats, string Mapping, string SdlVersion, KnownController? Known = null)
{
    /// <summary>The database's name for the device (with the system's after it when different), or the system's name.</summary>
    public string DisplayName => ControllerDb.DisplayName(Name, Guid);
}

/// <summary>One look at a joystick: the gamepad controls held down, the six gamepad axes, and every raw button, axis and hat.</summary>
public sealed record PadSnapshot(IReadOnlySet<PadControl> Controls, IReadOnlyList<short> GamepadAxes, IReadOnlyList<bool> Buttons, IReadOnlyList<short> Axes, IReadOnlyList<byte> Hats)
{
    public static readonly PadSnapshot Empty = new(new HashSet<PadControl>(), [], [], [], []);
}

/// <summary>
/// Watches one joystick while the player presses every button and moves every stick and trigger, and writes down what it saw: which
/// controls and raw buttons were pressed, how far each axis moved, and the order things happened in. The result, with the device's
/// identity, is what is sent with a controller problem report.
/// </summary>
public sealed class ControllerCapture(PadDetails details)
{
    private static readonly string[] GamepadAxisNames = ["left stick X", "left stick Y", "right stick X", "right stick Y", "left trigger", "right trigger"];

    /// <summary>An axis counts as moved once it has travelled this far (of 65535).</summary>
    public const int MovedBy = 16000;

    /// <summary>The first time an axis goes this far from where it rested, in a direction, it is written in the log.</summary>
    private const int LogAt = 12000;

    /// <summary>The most events kept in the log (the first ones: the order the player went through the pad in).</summary>
    public const int MaxLog = 300;

    private readonly Dictionary<PadControl, int> _presses = [];
    private readonly List<string> _log = [];
    private PadSnapshot _previous = PadSnapshot.Empty;
    private int[] _buttonPresses = [];
    private short[] _axisMin = [], _axisMax = [], _axisRest = [];
    private bool[] _axisPast = [];       // [axis * 2 + (0 = negative, 1 = positive)]: logged once the axis has gone that far that way
    private int[] _hatSeen = [];
    private short[] _gamepadMin = [], _gamepadMax = [], _gamepadRest = [];
    private bool _started;

    public PadDetails Details { get; } = details;

    public int Updates { get; private set; }

    public IReadOnlyList<string> Log => _log;

    public IReadOnlyDictionary<PadControl, int> Presses => _presses;

    /// <summary>The gamepad controls, buttons and stick or trigger directions, that have been pressed or pushed.</summary>
    public int ControlsSeen => _presses.Count;

    public static int ControlsTotal => PadControls.All.Count;

    /// <summary>The controls this pad is expected to have: those the database lists, or every control when it is not known.</summary>
    public IReadOnlySet<PadControl> ControlsOnPad
    {
        get
        {
            IReadOnlySet<PadControl>? listed = Details.Known?.Controls;
            return listed is { Count: > 0 } ? listed : PadControls.All.ToHashSet();
        }
    }

    /// <summary>True when the database says this pad has no <paramref name="control"/>.</summary>
    public bool AbsentPerDatabase(PadControl control) => !ControlsOnPad.Contains(control);

    /// <summary>How many controls there are to find on this pad.</summary>
    public int ControlsExpected => ControlsOnPad.Count;

    /// <summary>How many of the pad's expected controls have been seen.</summary>
    public int ExpectedSeen => _presses.Keys.Count(ControlsOnPad.Contains);

    public int RawButtonsSeen => _buttonPresses.Count(n => n > 0);

    public int RawAxesMoved => _axisMin.Select((min, i) => _axisMax[i] - min >= MovedBy).Count(moved => moved);

    public int HatsSeen => _hatSeen.Count(mask => mask != 0);

    public bool ButtonSeen(int index) => index < _buttonPresses.Length && _buttonPresses[index] > 0;

    public bool AxisMoved(int index) => index < _axisMin.Length && _axisMax[index] - _axisMin[index] >= MovedBy;

    public (short Min, short Max) AxisRange(int index) => index < _axisMin.Length ? (_axisMin[index], _axisMax[index]) : ((short)0, (short)0);

    public int HatMask(int index) => index < _hatSeen.Length ? _hatSeen[index] : 0;

    public bool Seen(PadControl control) => _presses.ContainsKey(control);

    /// <summary>Takes one look at the joystick, <paramref name="at"/> after the test began.</summary>
    public void Update(PadSnapshot now, TimeSpan at)
    {
        if (!_started) Start(now);
        Updates++;
        string t = $"+{at.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture)}s";

        foreach (PadControl control in now.Controls.Where(c => !_previous.Controls.Contains(c)).OrderBy(c => c))
        {
            _presses[control] = _presses.GetValueOrDefault(control) + 1;
            Add($"{t} {control.Label()} pressed");
        }

        for (int i = 0; i < now.Buttons.Count && i < _buttonPresses.Length; i++)
            if (now.Buttons[i] && !(i < _previous.Buttons.Count && _previous.Buttons[i]))
            {
                _buttonPresses[i]++;
                Add($"{t} raw button {i} pressed");
            }

        for (int i = 0; i < now.Axes.Count && i < _axisMin.Length; i++)
        {
            short v = now.Axes[i];
            _axisMin[i] = Math.Min(_axisMin[i], v);
            _axisMax[i] = Math.Max(_axisMax[i], v);
            int delta = v - _axisRest[i];
            if (!_axisPast[i * 2 + 1] && delta >= LogAt) { _axisPast[i * 2 + 1] = true; Add($"{t} raw axis {i} went up to {v}"); }
            if (!_axisPast[i * 2] && -delta >= LogAt) { _axisPast[i * 2] = true; Add($"{t} raw axis {i} went down to {v}"); }
        }

        for (int i = 0; i < now.Hats.Count && i < _hatSeen.Length; i++)
        {
            byte h = now.Hats[i];
            if (h == 0 || (i < _previous.Hats.Count && _previous.Hats[i] == h)) continue;
            _hatSeen[i] |= h;
            Add($"{t} raw hat {i} {HatName(h)}");
        }

        for (int i = 0; i < now.GamepadAxes.Count && i < _gamepadMin.Length; i++)
        {
            _gamepadMin[i] = Math.Min(_gamepadMin[i], now.GamepadAxes[i]);
            _gamepadMax[i] = Math.Max(_gamepadMax[i], now.GamepadAxes[i]);
        }
        _previous = now;
    }

    private void Start(PadSnapshot first)
    {
        _started = true;
        _buttonPresses = new int[Math.Max(Details.Buttons, first.Buttons.Count)];
        int axes = Math.Max(Details.Axes, first.Axes.Count);
        _axisMin = new short[axes]; _axisMax = new short[axes]; _axisRest = new short[axes];
        for (int i = 0; i < first.Axes.Count; i++) { _axisMin[i] = _axisMax[i] = _axisRest[i] = first.Axes[i]; }
        _axisPast = new bool[axes * 2];
        _hatSeen = new int[Math.Max(Details.Hats, first.Hats.Count)];
        _gamepadMin = [.. first.GamepadAxes]; _gamepadMax = [.. first.GamepadAxes]; _gamepadRest = [.. first.GamepadAxes];
        if (_gamepadMin.Length == 0) { _gamepadMin = new short[6]; _gamepadMax = new short[6]; _gamepadRest = new short[6]; }
    }

    private void Add(string line)
    {
        if (_log.Count < MaxLog) _log.Add(line);
        else if (_log.Count == MaxLog) _log.Add("(more events not listed)");
    }

    public static string HatName(byte mask)
    {
        List<string> parts = new();
        if ((mask & 1) != 0) parts.Add("up");
        if ((mask & 2) != 0) parts.Add("right");
        if ((mask & 4) != 0) parts.Add("down");
        if ((mask & 8) != 0) parts.Add("left");
        return parts.Count == 0 ? "centre" : string.Join('+', parts);
    }

    /// <summary>The identity of the device and everything seen, as plain text for a report.</summary>
    public string ReportText()
    {
        PadDetails d = Details;
        StringBuilder text = new();
        text.AppendLine("DEVICE");
        text.AppendLine($"Name: {d.Name}");
        text.AppendLine($"UID (SDL GUID): {d.Guid}");
        text.AppendLine($"USB vendor:product: {d.VendorId:x4}:{d.ProductId:x4} (version {d.ProductVersion:x4})");
        text.AppendLine($"SDL: {d.SdlVersion}; {(d.IsGamepad ? "recognised as a gamepad" : "NOT recognised as a gamepad")}{(d.GamepadType.Length > 0 ? $", type {d.GamepadType}" : "")}");
        text.AppendLine($"Joystick number: {d.JoystickIndex}");
        text.AppendLine($"Raw: {d.Buttons} buttons, {d.Axes} axes, {d.Hats} hats");
        if (d.Mapping.Length > 0) text.AppendLine($"SDL mapping: {d.Mapping}");

        text.AppendLine();
        text.AppendLine("CONTROLLER DATABASE (SDL_GameControllerDB)");
        if (d.Known is { } known)
        {
            text.AppendLine($"Known as: {known.Name} ({(known.Exact ? "same GUID" : "same USB vendor:product only, so a guess")}, entry for {(known.Platform.Length > 0 ? known.Platform : "any system")})");
            text.AppendLine($"Entry GUID: {known.Guid}");
            text.AppendLine($"Database mapping: {known.Mapping}");
            List<string> has = PadControls.All.Where(known.Controls.Contains).Select(c => c.Label()).ToList();
            List<string> lacks = PadControls.All.Where(c => !known.Controls.Contains(c)).Select(c => c.Label()).ToList();
            text.AppendLine($"Database says it has: {(has.Count > 0 ? string.Join(", ", has) : "nothing listed")}");
            text.AppendLine($"Database says it lacks: {(lacks.Count > 0 ? string.Join(", ", lacks) : "nothing")}");
            if (known.Extras.Count > 0) text.AppendLine($"Database also lists: {string.Join(", ", known.Extras)}");
            List<string> surprise = _presses.Keys.Where(c => !known.Controls.Contains(c)).OrderBy(c => c).Select(c => c.Label()).ToList();
            if (surprise.Count > 0) text.AppendLine($"Seen although the database says it lacks them: {string.Join(", ", surprise)}");
        }
        else text.AppendLine("Not in the controller database.");

        text.AppendLine();
        text.AppendLine("GAMEPAD CONTROLS PRESSED");
        text.AppendLine(d.Known is null ? $"{ControlsSeen} of {ControlsTotal} seen" : $"{ExpectedSeen} of {ControlsExpected} seen that the database says the pad has");
        foreach (PadControl control in PadControls.All)
            text.AppendLine($"  {control.Label()}: {(_presses.TryGetValue(control, out int n) ? $"pressed {n} time(s)" : d.Known is not null && AbsentPerDatabase(control) ? "not on this pad (per the database)" : "NOT SEEN")}");

        text.AppendLine();
        text.AppendLine("GAMEPAD AXES");
        for (int i = 0; i < _gamepadMin.Length && i < GamepadAxisNames.Length; i++)
            text.AppendLine($"  {GamepadAxisNames[i]}: from {_gamepadMin[i]} to {_gamepadMax[i]} (at rest {_gamepadRest[i]})");

        text.AppendLine();
        text.AppendLine("RAW BUTTONS");
        text.AppendLine($"{RawButtonsSeen} of {_buttonPresses.Length} seen");
        for (int i = 0; i < _buttonPresses.Length; i++) text.AppendLine($"  button {i}: {(_buttonPresses[i] > 0 ? $"pressed {_buttonPresses[i]} time(s)" : "NOT SEEN")}");

        text.AppendLine();
        text.AppendLine("RAW AXES");
        text.AppendLine($"{RawAxesMoved} of {_axisMin.Length} moved");
        for (int i = 0; i < _axisMin.Length; i++)
            text.AppendLine($"  axis {i}: from {_axisMin[i]} to {_axisMax[i]} (at rest {_axisRest[i]}){(AxisMoved(i) ? "" : " NOT MOVED")}");

        text.AppendLine();
        text.AppendLine("RAW HATS");
        for (int i = 0; i < _hatSeen.Length; i++)
        {
            List<string> seen = new();
            foreach ((int bit, string? name) in new[] { (1, "up"), (2, "right"), (4, "down"), (8, "left") }) if ((_hatSeen[i] & bit) != 0) seen.Add(name);
            text.AppendLine($"  hat {i}: {(seen.Count > 0 ? string.Join(", ", seen) : "NOT SEEN")}");
        }

        text.AppendLine();
        text.AppendLine("WHAT HAPPENED, IN ORDER");
        foreach (string line in _log) text.AppendLine("  " + line);
        return text.ToString().TrimEnd();
    }
}
