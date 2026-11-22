namespace RommFrontend.Core.Emulators;

/// <summary>
/// PCSX2 binds only keyboard keys by default. This adds the first two gamepads (Xbox, DualShock, DualSense...) through SDL
/// beside them, using the same names as DuckStation, since both read pads the same way.
/// </summary>
public static class Pcsx2Controls
{
    private const string Section = "Pad1";
    private const int PadsBound = 2;

    public static void Apply(IniFile ini)
    {
        foreach ((string? control, string? sdl) in DuckStationControls.PadMap)
        {
            if (ini.HasValue(Section, control, "SDL-")) continue;   // already added, or the player's own gamepad setup
            for (int pad = 0; pad < PadsBound; pad++)
            {
                string value = $"SDL-{pad}/{sdl}";
                if (ini.Get(Section, control) is null && pad == 0) ini.Set(Section, control, value);
                else ini.Append(Section, control, value);
            }
        }
    }
}
