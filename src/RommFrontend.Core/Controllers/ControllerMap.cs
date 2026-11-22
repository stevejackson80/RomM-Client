using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Controllers;

/// <summary>
/// Which control of a gamepad drives each control of a platform's controller: what the player chose for this pad and platform,
/// and for everything they did not choose, the platform's default: the control that sits where the platform's own control does.
/// </summary>
public static class ControllerMap
{
    public static PadControl Resolve(AppSettings settings, GamepadInfo? pad, string platformSlug, ControllerSlot slot) =>
        pad is not null && settings.ControllerChoice(pad.Key, platformSlug, slot.Id) is { } chosen ? chosen : slot.Default;

    /// <summary>The control for every slot of the platform's controller, keyed by slot id.</summary>
    public static IReadOnlyDictionary<string, PadControl> For(AppSettings settings, GamepadInfo? pad, string platformSlug) =>
        PlatformControllers.For(platformSlug).Slots.ToDictionary(s => s.Id, s => Resolve(settings, pad, platformSlug, s));

    /// <summary>Whether the player has turned a switch of the platform's controller on (an inverted stick) for this pad.</summary>
    public static bool ToggleOn(AppSettings settings, GamepadInfo? pad, string platformSlug, string toggleId) =>
        pad is not null && settings.ControllerToggle(pad.Key, platformSlug, toggleId);

    /// <summary>The switches turned on for this pad and platform.</summary>
    public static IReadOnlySet<string> Toggles(AppSettings settings, GamepadInfo? pad, string platformSlug) =>
        PlatformControllers.For(platformSlug).Toggles.Where(t => ToggleOn(settings, pad, platformSlug, t.Id)).Select(t => t.Id).ToHashSet();

    /// <summary>How many controls the player has changed from the default for this pad and platform, and how many switches they have turned on.</summary>
    public static int Changed(AppSettings settings, GamepadInfo? pad, string platformSlug) =>
        pad is null ? 0 : PlatformControllers.For(platformSlug).Slots.Count(s => Resolve(settings, pad, platformSlug, s) != s.Default) + Toggles(settings, pad, platformSlug).Count;

    /// <summary>A pad that is remembered but not connected, rebuilt from the key and name it was stored under.</summary>
    public static GamepadInfo PadFromKey(string key, string name)
    {
        string[] parts = key.Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out int vendor)
            && int.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out int product)
            ? new GamepadInfo(name, GamepadFamily.Other, vendor, product)
            : new GamepadInfo(string.IsNullOrEmpty(name) ? key : name, GamepadFamily.Other);
    }
}
