using System.Diagnostics;
using System.Globalization;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Input;

/// <summary>
/// Finds the GUID Cemu's SDL gives a pad. Cemu reads an Xbox-style pad through the raw HID driver, this app through XInput, and the two make
/// different GUIDs for the same pad, while Cemu's profile must carry its own. SDL builds its driver list once, at start, so the app runs
/// itself briefly with <c>SDL_XINPUT_ENABLED=0</c> (<c>RommFrontend --sdl-guids</c>), which lists the pads the way Cemu sees them.
/// </summary>
internal static class CemuGuidProbe
{
    /// <summary>The probe: one line per joystick, "vendor product guid" (hex).</summary>
    public static int Print()
    {
        if (!Sdl.TryInit()) return 1;
        foreach (uint id in Sdl.Joysticks())
            Console.WriteLine($"{Sdl.JoystickVendor(id):x4} {Sdl.JoystickProduct(id):x4} {Sdl.JoystickGuid(id)}");
        Sdl.Quit();
        return 0;
    }

    public static IReadOnlyList<string> Guids(GamepadInfo pad)
    {
        List<(int, int, string)> seen = new();
        try
        {
            ProcessStartInfo start = new(Environment.ProcessPath!, "--sdl-guids")
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            };
            start.Environment["SDL_XINPUT_ENABLED"] = "0";
            using (Process? process = Process.Start(start))
            {
                if (process is not null)
                {
                    Task<string> text = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(8000)) { try { process.Kill(); } catch { } }
                    else
                        foreach (string line in text.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        {
                            string[] parts = line.Split(' ');
                            if (parts.Length == 3
                                && int.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int vendor)
                                && int.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int product))
                                seen.Add((vendor, product, parts[2]));
                        }
                }
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { }
        return CemuControls.CemuGuids(pad, seen);
    }
}
