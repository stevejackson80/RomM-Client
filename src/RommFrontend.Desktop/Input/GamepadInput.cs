using Avalonia.Threading;
using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Input;

/// <summary>
/// Reads every connected controller and turns presses into the same actions the keyboard produces, with auto-repeat.
/// Whichever kind of pad was used last decides whether the screen shows Xbox or PlayStation button names.
/// </summary>
internal sealed class GamepadInput : IDisposable, IPadProbe, IJoystickSource
{
    private static readonly TimeSpan Rescan = TimeSpan.FromSeconds(2);

    private readonly Func<bool> _windowActive;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<uint, nint> _open = new();
    private readonly ActionRepeater _repeater = new();
    private readonly QuitCombo _quit = new();
    private DateTime _nextScan;
    private bool _started;

    public GamepadInput(Func<bool> windowActive)
    {
        _windowActive = windowActive;
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => Poll();
    }

    /// <summary>A navigation action from a controller.</summary>
    public event Action<InputAction>? ActionRaised;

    /// <summary>The kind of controller that was just used.</summary>
    public event Action<InputSource>? DeviceUsed;

    /// <summary>Raised when the quit chord (Back + Start) has been held long enough while <see cref="Enabled"/> is false.</summary>
    public event Action? QuitGameRequested;

    /// <summary>False while a game owns the screen: navigation is ignored, but the quit chord is still watched.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The kind of controller connected right now, or null if none (used to pick the button names before any input).</summary>
    public InputSource? Connected { get; private set; }

    /// <summary>True if controller support could be started on this system.</summary>
    public bool Available => _started;

    public bool Start()
    {
        _started = Sdl.TryInit();
        if (_started)
        {
            Sdl.Update();
            Rescan_();   // so the button names are right before the first press
            _nextScan = DateTime.UtcNow + Rescan;
            _timer.Start();
        }
        return _started;
    }

    private readonly HashSet<string> _triedDatabase = [];
    private readonly HashSet<string> _fromDatabase = [];

    /// <summary>
    /// A joystick SDL does not know as a gamepad but the controller database lists exactly gets its mapping from there, so the app (and the
    /// emulators it starts) can use it. A pad SDL already knows is never touched: its behaviour must not change. Each device is tried once.
    /// </summary>
    private void AddDatabaseMappings()
    {
        foreach (var id in Sdl.Joysticks().Where(i => !Sdl.IsGamepad(i)))
        {
            var guid = Sdl.JoystickGuid(id);
            if (!_triedDatabase.Add(guid)) continue;
            if (RommFrontend.Core.Controllers.ControllerDb.Default.SdlMappingFor(guid) is { } line && Sdl.AddMapping(line) >= 0) _fromDatabase.Add(guid);
        }
    }

    private void Rescan_()
    {
        AddDatabaseMappings();
        var ids = Sdl.Gamepads();
        foreach (var gone in _open.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            Sdl.Close(_open[gone]);
            _open.Remove(gone);
        }
        foreach (var id in ids.Where(id => !_open.ContainsKey(id)))
            if (Sdl.Open(id) is var pad && pad != 0) _open[id] = pad;

        Connected = _open.Count == 0 ? null
            : SourceOf(_open.Values.FirstOrDefault(p => Sdl.IsPlayStation(Sdl.Type(p)), _open.Values.First()));
    }

    /// <summary>
    /// The controller the player is using, for setting an emulator up to read it: the one that last gave a command, or the first
    /// connected one before anything has been pressed (null when none is connected). With several controllers connected, picking
    /// the first would set the emulator up for one the player is not holding.
    /// </summary>
    public RommFrontend.Core.Emulators.GamepadInfo? Primary
    {
        get
        {
            var pad = _lastUsed is { } id && _open.TryGetValue(id, out var used) ? used : _open.Values.FirstOrDefault();
            if (pad == 0) return null;
            var type = Sdl.Type(pad);
            var family = Sdl.IsPlayStation(type) ? RommFrontend.Core.Emulators.GamepadFamily.PlayStation
                : Sdl.IsXbox(type) ? RommFrontend.Core.Emulators.GamepadFamily.Xbox : RommFrontend.Core.Emulators.GamepadFamily.Other;
            return new RommFrontend.Core.Emulators.GamepadInfo(Sdl.Name(pad), family, Sdl.Vendor(pad), Sdl.Product(pad), Sdl.Guid(pad), Sdl.Mapping(pad), Sdl.JoystickIndex(pad), Sdl.IsNintendo(type), _fromDatabase.Contains(Sdl.Guid(pad)));
        }
    }

    private uint? _lastUsed;

    // ------------------------------------------------------------------ the controller screen's view of the pads

    private RommFrontend.Core.Emulators.GamepadInfo InfoOf(nint pad)
    {
        var type = Sdl.Type(pad);
        var family = Sdl.IsPlayStation(type) ? RommFrontend.Core.Emulators.GamepadFamily.PlayStation
            : Sdl.IsXbox(type) ? RommFrontend.Core.Emulators.GamepadFamily.Xbox : RommFrontend.Core.Emulators.GamepadFamily.Other;
        return new RommFrontend.Core.Emulators.GamepadInfo(Sdl.Name(pad), family, Sdl.Vendor(pad), Sdl.Product(pad), Sdl.Guid(pad), Sdl.Mapping(pad), Sdl.JoystickIndex(pad), Sdl.IsNintendo(type), _fromDatabase.Contains(Sdl.Guid(pad)));
    }

    private InputSource SourceOf(nint pad) => InfoOf(pad).Glyphs;

    public IReadOnlyList<RommFrontend.Core.Emulators.GamepadInfo> Attached => _open.Values.Select(InfoOf).ToList();

    public RommFrontend.Core.Emulators.GamepadInfo? Active => Primary;

    /// <summary>A stick or trigger counts as pressed once it is pushed well past the middle.</summary>
    private const int StickPressed = 20000, TriggerPressed = 16000;

    public IReadOnlySet<RommFrontend.Core.Controllers.PadControl> Pressed(RommFrontend.Core.Emulators.GamepadInfo pad)
    {
        var held = new HashSet<RommFrontend.Core.Controllers.PadControl>();
        foreach (var p in _open.Values.Where(p => InfoOf(p).Key == pad.Key))
        {
            // SDL's button numbers 0-14 are the first fifteen controls, in the same order.
            for (var b = 0; b <= Sdl.ButtonDpadRight; b++)
                if (Sdl.Button(p, b)) held.Add((RommFrontend.Core.Controllers.PadControl)b);
            var lx = Sdl.Axis(p, Sdl.AxisLeftX); var ly = Sdl.Axis(p, Sdl.AxisLeftY);
            var rx = Sdl.Axis(p, Sdl.AxisRightX); var ry = Sdl.Axis(p, Sdl.AxisRightY);
            if (lx < -StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.LeftStickLeft);
            if (lx > StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.LeftStickRight);
            if (ly < -StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.LeftStickUp);   // SDL has "up" negative
            if (ly > StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.LeftStickDown);
            if (rx < -StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.RightStickLeft);
            if (rx > StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.RightStickRight);
            if (ry < -StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.RightStickUp);
            if (ry > StickPressed) held.Add(RommFrontend.Core.Controllers.PadControl.RightStickDown);
            if (Sdl.Axis(p, Sdl.AxisLeftTrigger) > TriggerPressed) held.Add(RommFrontend.Core.Controllers.PadControl.LeftTrigger);
            if (Sdl.Axis(p, Sdl.AxisRightTrigger) > TriggerPressed) held.Add(RommFrontend.Core.Controllers.PadControl.RightTrigger);
        }
        return held;
    }

    public bool NavigationEnabled { set => Enabled = value; }

    // ------------------------------------------------------------------ every joystick, for the controller test

    public IReadOnlyList<JoystickEntry> Joysticks() =>
        Sdl.Joysticks().Select((id, index) => new JoystickEntry(id, index, Sdl.JoystickName(id), Sdl.JoystickGuid(id), Sdl.JoystickVendor(id), Sdl.JoystickProduct(id), Sdl.IsGamepad(id))).ToList();

    public IJoystickReader? Open(JoystickEntry joystick) => SdlJoystickReader.Open(joystick);

    public string? ActiveGuid => Primary?.Guid;

    private static PadState Read(nint pad) => new(
        Up: Sdl.Button(pad, Sdl.ButtonDpadUp), Down: Sdl.Button(pad, Sdl.ButtonDpadDown),
        Left: Sdl.Button(pad, Sdl.ButtonDpadLeft), Right: Sdl.Button(pad, Sdl.ButtonDpadRight),
        South: Sdl.Button(pad, Sdl.ButtonSouth), East: Sdl.Button(pad, Sdl.ButtonEast),
        West: Sdl.Button(pad, Sdl.ButtonWest), North: Sdl.Button(pad, Sdl.ButtonNorth),
        Back: Sdl.Button(pad, Sdl.ButtonBack), Start: Sdl.Button(pad, Sdl.ButtonStart),
        LeftShoulder: Sdl.Button(pad, Sdl.ButtonLeftShoulder), RightShoulder: Sdl.Button(pad, Sdl.ButtonRightShoulder),
        StickX: Sdl.Axis(pad, Sdl.AxisLeftX),
        StickY: (short)-Math.Clamp((int)Sdl.Axis(pad, Sdl.AxisLeftY), -32767, 32767),   // SDL has "up" negative
        RightTrigger: Sdl.Axis(pad, Sdl.AxisRightTrigger));

    private void Poll()
    {
        var now = DateTime.UtcNow;
        Sdl.Update();
        if (now >= _nextScan) { _nextScan = now + Rescan; Rescan_(); }

        if (!Enabled)
        {
            _repeater.Reset();
            var chord = _open.Values.Any(p => PadMapper.IsQuitChord(Read(p)));
            if (_quit.Update(chord, now)) QuitGameRequested?.Invoke();
            return;
        }
        _quit.Reset();
        if (!_windowActive()) { _repeater.Reset(); return; }

        var held = new HashSet<InputAction>();
        InputSource? used = null;
        foreach (var (id, pad) in _open)
        {
            var before = held.Count;
            PadMapper.Map(Read(pad), held);
            if (held.Count > before)
            {
                used = SourceOf(pad);
                _lastUsed = id;
            }
        }

        if (used is { } device) DeviceUsed?.Invoke(device);
        foreach (var action in _repeater.Update(held, now)) ActionRaised?.Invoke(action);
    }

    public void Dispose()
    {
        _timer.Stop();
        foreach (var pad in _open.Values) Sdl.Close(pad);
        _open.Clear();
        if (_started) Sdl.Quit();
    }
}
