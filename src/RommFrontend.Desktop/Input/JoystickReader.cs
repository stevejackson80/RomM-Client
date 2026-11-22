using RommFrontend.Core.Controllers;

namespace RommFrontend.Desktop.Input;

/// <summary>A joystick connected to the computer, whether or not SDL knows it as a gamepad.</summary>
internal sealed record JoystickEntry(uint Id, int Index, string Name, string Guid, int VendorId, int ProductId, bool IsGamepad)
{
    public string Title => $"{ControllerDb.DisplayName(Name, Guid)}  ({VendorId:x4}:{ProductId:x4}){(IsGamepad ? "" : "  not a gamepad to SDL")}";
}

/// <summary>Reads one joystick completely: every raw button, axis and hat, and the gamepad controls too when SDL knows it as a gamepad.</summary>
internal interface IJoystickReader : IDisposable
{
    PadDetails Details { get; }

    PadSnapshot Read();
}

/// <summary>What the controller test needs: every joystick, a way to read one, and a way to stop presses from also being commands.</summary>
internal interface IJoystickSource
{
    IReadOnlyList<JoystickEntry> Joysticks();

    IJoystickReader? Open(JoystickEntry joystick);

    /// <summary>While false, controller presses are not turned into navigation, so a test can see every button (including Back).</summary>
    bool NavigationEnabled { set; }

    /// <summary>The GUID of the pad the player is using, to start the test on it.</summary>
    string? ActiveGuid { get; }
}

/// <summary>No controller support (SDL could not be loaded), or a test with no devices.</summary>
internal sealed class NoJoysticks : IJoystickSource
{
    public IReadOnlyList<JoystickEntry> Joysticks() => [];
    public IJoystickReader? Open(JoystickEntry joystick) => null;
    public bool NavigationEnabled { set { } }
    public string? ActiveGuid => null;
}

internal sealed class SdlJoystickReader : IJoystickReader
{
    private readonly nint _joystick;
    private readonly nint _gamepad;
    private readonly int _buttons, _axes, _hats;

    public PadDetails Details { get; }

    private SdlJoystickReader(JoystickEntry entry, nint joystick, nint gamepad)
    {
        _joystick = joystick;
        _gamepad = gamepad;
        _buttons = Sdl.JoystickButtons(joystick);
        _axes = Sdl.JoystickAxes(joystick);
        _hats = Sdl.JoystickHats(joystick);
        Details = new PadDetails(entry.Name, entry.Guid, entry.VendorId, entry.ProductId, Sdl.JoystickVersion(joystick), entry.IsGamepad,
            entry.IsGamepad ? Sdl.GamepadTypeName(Sdl.GamepadTypeFor(entry.Id)) : "", entry.Index, _buttons, _axes, _hats,
            entry.IsGamepad ? Sdl.MappingFor(entry.Id) : "", Sdl.Version(), ControllerDb.Default.Find(entry.Guid));
    }

    public static SdlJoystickReader? Open(JoystickEntry entry)
    {
        nint joystick = Sdl.OpenJoystick(entry.Id);
        if (joystick == 0) return null;
        nint gamepad = entry.IsGamepad ? Sdl.Open(entry.Id) : 0;
        return new SdlJoystickReader(entry, joystick, gamepad);
    }

    /// <summary>A stick or trigger counts as held once it is pushed well past the middle.</summary>
    private const int StickPressed = 20000, TriggerPressed = 16000;

    public PadSnapshot Read()
    {
        Sdl.Update();
        bool[] buttons = new bool[_buttons];
        for (int i = 0; i < _buttons; i++) buttons[i] = Sdl.JoystickButton(_joystick, i);
        short[] axes = new short[_axes];
        for (int i = 0; i < _axes; i++) axes[i] = Sdl.JoystickAxis(_joystick, i);
        byte[] hats = new byte[_hats];
        for (int i = 0; i < _hats; i++) hats[i] = Sdl.JoystickHat(_joystick, i);

        HashSet<PadControl> controls = new();
        short[] gamepadAxes = new short[6];
        if (_gamepad != 0)
        {
            for (int b = 0; b <= Sdl.ButtonDpadRight; b++) if (Sdl.Button(_gamepad, b)) controls.Add((PadControl)b);
            for (int a = 0; a < 6; a++) gamepadAxes[a] = Sdl.Axis(_gamepad, a);
            if (gamepadAxes[0] < -StickPressed) controls.Add(PadControl.LeftStickLeft);
            if (gamepadAxes[0] > StickPressed) controls.Add(PadControl.LeftStickRight);
            if (gamepadAxes[1] < -StickPressed) controls.Add(PadControl.LeftStickUp);
            if (gamepadAxes[1] > StickPressed) controls.Add(PadControl.LeftStickDown);
            if (gamepadAxes[2] < -StickPressed) controls.Add(PadControl.RightStickLeft);
            if (gamepadAxes[2] > StickPressed) controls.Add(PadControl.RightStickRight);
            if (gamepadAxes[3] < -StickPressed) controls.Add(PadControl.RightStickUp);
            if (gamepadAxes[3] > StickPressed) controls.Add(PadControl.RightStickDown);
            if (gamepadAxes[4] > TriggerPressed) controls.Add(PadControl.LeftTrigger);
            if (gamepadAxes[5] > TriggerPressed) controls.Add(PadControl.RightTrigger);
        }
        return new PadSnapshot(controls, gamepadAxes, buttons, axes, hats);
    }

    public void Dispose()
    {
        if (_gamepad != 0) Sdl.Close(_gamepad);
        Sdl.CloseJoystick(_joystick);
    }
}
