using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Views;

/// <summary>The per-game "Wii pointer" choice shown in a Wii game's options.</summary>
internal static class WiiPointerMenu
{
    public static readonly WiiPointerMode[] Modes = [WiiPointerMode.RightStick, WiiPointerMode.Motion, WiiPointerMode.MotionReversed];

    public static string Label(WiiPointerMode mode) => mode switch
    {
        WiiPointerMode.Motion => "Motion (move the controller)",
        WiiPointerMode.MotionReversed => "Motion, left/right reversed",
        _ => "Right stick",
    };

    /// <summary>The short value shown beside the "Wii pointer" row.</summary>
    public static string Value(WiiPointerMode mode) => mode switch
    {
        WiiPointerMode.Motion => "Motion",
        WiiPointerMode.MotionReversed => "Motion, reversed",
        _ => "Right stick",
    };

    /// <summary>The choices, with a tick on the current one.</summary>
    public static IReadOnlyList<MenuEntry> Entries(WiiPointerMode current) =>
        Modes.Select(m => new MenuEntry(m == current ? "check" : "play", Label(m))).ToList();

    public static bool IsWii(string? platformSlug) => platformSlug is not null && PlatformCatalog.Canonical(platformSlug) == "wii";
}
