using System.Text.RegularExpressions;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Sets Virtual Jaguar's controller type so the pad's X, Y and Z buttons reach the game. The core feeds RetroPad X, L2 and R2 to the Pro
/// Controller's X, Y and Z only when "Port 1 > Controller Type" is "Pro Controller (6-button)"; otherwise those three RetroPad buttons press
/// keypad 0, 3 and 4. The option key (<c>virtualjaguar_p1_device</c>), its value (<c>pad_pro</c>) and the RetroPad buttons come from the core's
/// source (<c>libretro_core_options.h</c> and <c>libretro.c</c>); the options folder name ("Virtual Jaguar") is the core's library name and
/// has not been checked against a running core.
/// </summary>
public static partial class VirtualJaguarOptions
{
    /// <summary>The core option that picks the port 1 controller.</summary>
    public const string Key = "virtualjaguar_p1_device";

    /// <summary>The value for the six-button Pro Controller.</summary>
    public const string ProController = "pad_pro";

    [GeneratedRegex("^virtualjaguar_p1_device\\s*=\\s*\"([^\"]*)\"", RegexOptions.Multiline)]
    private static partial Regex ChosenDevice();

    /// <summary>
    /// Selects the Pro Controller for the game about to start, unless the player picked some other controller type in the core's own menu
    /// (a Team Tap, the light gun and so on), which is left alone. "Auto" and an earlier Pro Controller are replaced with the Pro Controller.
    /// </summary>
    public static void Apply(string installDir)
    {
        string file = Path.Combine(installDir, "config", "Virtual Jaguar", "Virtual Jaguar.opt");
        if (File.Exists(file))
        {
            Match chosen = ChosenDevice().Match(File.ReadAllText(file));
            if (chosen.Success && chosen.Groups[1].Value is not ("auto" or ProController)) return;
        }
        FlatCfg cfg = new(file);
        cfg.Set(Key, ProController);
        cfg.Save();
    }
}
