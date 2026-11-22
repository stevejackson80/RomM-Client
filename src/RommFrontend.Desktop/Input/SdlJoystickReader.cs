using RommFrontend.Core.Controllers;

namespace RommFrontend.Desktop.Input;

/// <summary>Reads one pad's raw buttons, axes and hats through SDL.</summary>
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
