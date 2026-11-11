using RommFrontend.Core.Input;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace RommFrontend.App.Input;


/// <summary>Anything that can react to navigation input (views and dialogs).</summary>
public interface IInputHandler
{
    /// <returns>true if the action was consumed.</returns>
    bool Handle(InputAction action);
}

/// <summary>Merges keyboard and XInput gamepad input into <see cref="InputAction"/> events with auto-repeat.</summary>
public sealed class InputRouter : IDisposable
{
    private const uint ErrorSuccess = 0;
    private const short StickDeadzone = 16000;
    private static readonly TimeSpan RepeatDelay = TimeSpan.FromMilliseconds(380);
    private static readonly TimeSpan RepeatRate = TimeSpan.FromMilliseconds(70);

    private readonly Window _window;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<InputAction, (DateTime next, bool held)> _held = new();
    private readonly DateTime[] _nextProbe = new DateTime[4];
    private readonly bool[] _connected = new bool[4];

    public event Action<InputAction>? ActionRaised;

    /// <summary>The kind of input used most recently (or, before any input, the best guess from connected hardware).</summary>
    public InputSource ActiveDevice { get; private set; } = InputSource.KeyboardMouse;
    public event Action<InputSource>? ActiveDeviceChanged;

    /// <summary>True while a dialog wants raw typing (an on-screen keyboard is open).</summary>
    public bool CaptureText { get; set; }

    private bool _deviceChosen; // true once the player has actually used something

    private void SetDevice(InputSource device, bool byUser)
    {
        if (byUser) _deviceChosen = true;
        if (device == ActiveDevice) return;
        ActiveDevice = device;
        ActiveDeviceChanged?.Invoke(device);
    }

    /// <summary>Called by the window when the mouse is used, so hints switch back to keyboard names.</summary>
    public void NotifyMouseUsed() => SetDevice(InputSource.KeyboardMouse, byUser: true);

    /// <summary>Before any input: show the connected pad's names if there is one, otherwise keyboard.</summary>
    private void PickInitialDevice()
    {
        if (_connected.Any(c => c)) SetDevice(InputSource.Xbox, byUser: false);
        else if (_sonyIds.Count > 0) SetDevice(InputSource.PlayStation, byUser: false);
    }

    /// <summary>Disable while an emulator owns the screen/controller.</summary>
    public bool Enabled { get; set; } = true;

    public InputRouter(Window window)
    {
        _window = window;
        window.PreviewKeyDown += OnKeyDown;
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => PollGamepads();
        _timer.Start();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (!Enabled) return;
        SetDevice(InputSource.KeyboardMouse, byUser: true);
        var inText = Keyboard.FocusedElement is TextBoxBase or PasswordBox;
        var typing = inText || CaptureText; // Space, Backspace and '/' are characters here, not controls
        // WPF reports F10 as a "system key" (Key.System with SystemKey = F10), so it never matches Key.F10.
        // Only F10 is unwrapped: other system keys such as Alt+F4 must keep their normal meaning.
        var key = e.Key == Key.System && e.SystemKey == Key.F10 ? Key.F10 : e.Key;
        InputAction? a = key switch
        {
            Key.Up => InputAction.Up,
            Key.Down => InputAction.Down,
            Key.Left when !inText => InputAction.Left,
            Key.Right when !inText => InputAction.Right,
            Key.Enter => InputAction.Accept,
            Key.Space when !typing => InputAction.Accept,
            Key.Escape or Key.Back when !typing || e.Key == Key.Escape => InputAction.Back,
            Key.Tab when (Keyboard.Modifiers & ModifierKeys.Control) != 0 =>   // Ctrl+Tab / Ctrl+Shift+Tab change page
                (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? InputAction.PageLeft : InputAction.PageRight,
            Key.PageUp => InputAction.PageLeft,
            Key.PageDown => InputAction.PageRight,
            Key.F3 => InputAction.Search,
            Key.Oem2 when !typing => InputAction.Search, // '/'
            Key.F4 => InputAction.Options,
            Key.F10 => InputAction.Menu,
            Key.F6 => InputAction.Soundtrack,
            _ => null,
        };
        if (a is { } act) { e.Handled = true; ActionRaised?.Invoke(act); }
    }

    /// <summary>Raised when the player holds the quit buttons (Back+Start / Share+Options) while a game is running.</summary>
    public event Action? QuitGameRequested;

    private readonly QuitCombo _quitCombo = new();

    /// <summary>While a game owns the screen the menu is off, but the quit buttons are still watched.</summary>
    private void PollQuitCombo()
    {
        var now = DateTime.UtcNow;
        var down = false;
        for (uint i = 0; i < 4 && !down; i++)
        {
            if (!_connected[i] && now < _nextProbe[i]) continue;
            XInputGetStateSafe(i, out var st, out var ok);
            _connected[i] = ok;
            if (!ok) { _nextProbe[i] = now.AddSeconds(2); continue; }
            down = QuitCombo.IsXboxCombo(st.Gamepad.Buttons);
        }
        if (!down)
            foreach (var id in _sonyIds)
            {
                var info = new JoyInfoEx { Size = (uint)Marshal.SizeOf<JoyInfoEx>(), Flags = 0xFF };
                if (joyGetPosEx(id, ref info) == 0 && QuitCombo.IsSonyCombo(info.Buttons)) { down = true; break; }
            }
        if (_quitCombo.Update(down, now)) QuitGameRequested?.Invoke();
    }

    private void PollGamepads()
    {
        if (!Enabled) { PollQuitCombo(); _held.Clear(); return; }
        _quitCombo.Reset();
        if (!_window.IsActive) { _held.Clear(); return; }

        var now = DateTime.UtcNow;
        var xbox = new HashSet<InputAction>();
        var sony = new HashSet<InputAction>();
        for (uint i = 0; i < 4; i++)
        {
            if (!_connected[i] && now < _nextProbe[i]) continue; // don't hammer empty slots
            XInputGetStateSafe(i, out var st, out var ok);
            _connected[i] = ok;
            if (!ok) { _nextProbe[i] = now.AddSeconds(2); continue; }
            Collect(st.Gamepad, xbox);
        }
        PollSonyPads(now, sony);

        // Whichever pad was actually used last decides which button names we show.
        if (xbox.Count > 0) SetDevice(InputSource.Xbox, byUser: true);
        else if (sony.Count > 0) SetDevice(InputSource.PlayStation, byUser: true);
        else if (!_deviceChosen) PickInitialDevice();

        var pressed = new HashSet<InputAction>(xbox);
        pressed.UnionWith(sony);

        foreach (var key in _held.Keys.Where(k => !pressed.Contains(k)).ToList()) _held.Remove(key);
        foreach (var a in pressed)
        {
            if (!_held.TryGetValue(a, out var h))
            {
                _held[a] = (now + RepeatDelay, true);
                ActionRaised?.Invoke(a);
            }
            else if (IsRepeatable(a) && now >= h.next)
            {
                _held[a] = (now + RepeatRate, true);
                ActionRaised?.Invoke(a);
            }
        }
    }

    // ---------- PlayStation pads (DualShock 4 / DualSense) via the Windows joystick API ----------

    private readonly List<uint> _sonyIds = new();
    private DateTime _nextSonyScan;

    private void PollSonyPads(DateTime now, HashSet<InputAction> pressed)
    {
        if (now >= _nextSonyScan)
        {
            _nextSonyScan = now.AddSeconds(2);
            _sonyIds.Clear();
            for (uint id = 0; id < 16; id++)
            {
                try
                {
                    if (joyGetDevCapsW(id, out var caps, Marshal.SizeOf<JoyCaps>()) == 0 && caps.Mid == SonyPadMapper.SonyVendorId)
                        _sonyIds.Add(id);
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return; }
            }
        }

        foreach (var id in _sonyIds)
        {
            var info = new JoyInfoEx { Size = (uint)Marshal.SizeOf<JoyInfoEx>(), Flags = 0xFF };
            if (joyGetPosEx(id, ref info) != 0) { _nextSonyScan = now; continue; } // unplugged: rescan next tick
            SonyPadMapper.Map(info.Buttons, info.Pov, info.X, info.Y, pressed);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfoEx
    {
        public uint Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JoyCaps
    {
        public ushort Mid, Pid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint Xmin, Xmax, Ymin, Ymax, Zmin, Zmax, NumButtons, PeriodMin, PeriodMax;
        public uint Rmin, Rmax, Umin, Umax, Vmin, Vmax, Caps, MaxAxes, NumAxes, MaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string RegKey;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string OemVxD;
    }

    [DllImport("winmm.dll")] private static extern int joyGetPosEx(uint id, ref JoyInfoEx info);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern int joyGetDevCapsW(nuint id, out JoyCaps caps, int size);

    private static bool IsRepeatable(InputAction a) =>
        a is InputAction.Up or InputAction.Down or InputAction.Left or InputAction.Right
          or InputAction.PageLeft or InputAction.PageRight;

    private static void Collect(Gamepad g, HashSet<InputAction> set)
    {
        void If(bool cond, InputAction a) { if (cond) set.Add(a); }
        If((g.Buttons & 0x0001) != 0 || g.ThumbLY > StickDeadzone, InputAction.Up);
        If((g.Buttons & 0x0002) != 0 || g.ThumbLY < -StickDeadzone, InputAction.Down);
        If((g.Buttons & 0x0004) != 0 || g.ThumbLX < -StickDeadzone, InputAction.Left);
        If((g.Buttons & 0x0008) != 0 || g.ThumbLX > StickDeadzone, InputAction.Right);
        If((g.Buttons & 0x1000) != 0, InputAction.Accept);   // A
        If((g.Buttons & 0x2000) != 0, InputAction.Back);     // B
        If((g.Buttons & 0x4000) != 0, InputAction.Search);   // X
        If((g.Buttons & 0x8000) != 0, InputAction.Options);  // Y
        If((g.Buttons & 0x0100) != 0, InputAction.PageLeft); // LB
        If((g.Buttons & 0x0200) != 0, InputAction.PageRight);// RB
        If((g.Buttons & 0x0010) != 0, InputAction.Menu);     // Start
        If(g.RightTrigger > 128, InputAction.Soundtrack);   // RT
    }

    private static void XInputGetStateSafe(uint index, out XInputState state, out bool ok)
    {
        try { ok = XInputGetState(index, out state) == ErrorSuccess; }
        catch (DllNotFoundException) { state = default; ok = false; }
    }

    public void Dispose() { _timer.Stop(); _window.PreviewKeyDown -= OnKeyDown; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Gamepad
    {
        public ushort Buttons; public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState { public uint PacketNumber; public Gamepad Gamepad; }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint userIndex, out XInputState state);
}
