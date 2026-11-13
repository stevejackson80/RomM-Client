using RommFrontend.Core;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Desktop.Views;

/// <summary>The "Resume point" choice, shown in a game's options and in a platform's options (see <see cref="ResumePolicy"/>).</summary>
internal static class ResumeMenu
{
    /// <summary>The three choices, in the order they are listed.</summary>
    public static readonly ResumeChoice[] Choices = [ResumeChoice.Default, ResumeChoice.On, ResumeChoice.Off];

    /// <summary>The short value beside the "Resume point" row of a game.</summary>
    public static string GameValue(ResumeStatus status) => !status.Available
        ? "Not available"
        : (status.Enabled ? "On" : "Off") + (status.Source == ResumeSource.Platform ? " (platform setting)" : "");

    /// <summary>The short value beside the "Resume points" row of a platform.</summary>
    public static string PlatformValue(ResumeStatus status, ResumeChoice choice) => !status.Available
        ? "Not available"
        : choice switch { ResumeChoice.On => "On", ResumeChoice.Off => "Off", _ => status.Enabled ? "On (default)" : "Off" };

    private static MenuEntry Entry(bool current, string label, string? detail = null) => new(current ? "check" : "play", label, detail);

    /// <summary>A game's choices: follow its platform, or decide for this game alone.</summary>
    public static IReadOnlyList<MenuEntry> GameChoices(ResumeChoice current, ResumeStatus platformLevel) =>
    [
        Entry(current == ResumeChoice.Default, platformLevel.Enabled ? "Same as the platform (on)" : "Same as the platform (off)"),
        Entry(current == ResumeChoice.On, "On"),
        Entry(current == ResumeChoice.Off, "Off"),
    ];

    /// <summary>A platform's choices: on or off for all its games (a game can still decide for itself).</summary>
    public static IReadOnlyList<MenuEntry> PlatformChoices(ResumeChoice current) =>
    [
        Entry(current == ResumeChoice.Default, "Default (on where supported)"),
        Entry(current == ResumeChoice.On, "On"),
        Entry(current == ResumeChoice.Off, "Off"),
    ];

    /// <summary>The explanation shown instead of the choices when the emulator can't keep a resume point.</summary>
    public static string WhyNot(ResumeStatus status) =>
        status.Note + "\n\nA game's own saves (memory cards and the like) are not affected: they are always kept and synced.";

    /// <summary>What resume does, for the footer of the choices.</summary>
    public static string Explain(ResumeStatus status) =>
        status.Note + " A game's own saves always sync, whatever you choose here.";

    /// <summary>The emulator that plays a platform on this computer (or, with a game, that game: its own choice wins), or null.</summary>
    public static EmulatorDefinition? EmulatorFor(AppServices svc, string? platformSlug, int romId = 0) =>
        string.IsNullOrEmpty(platformSlug) ? null : svc.Emulators.GetRequirement(platformSlug, romId)?.Emulator;
}
