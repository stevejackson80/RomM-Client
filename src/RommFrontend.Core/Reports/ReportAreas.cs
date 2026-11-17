namespace RommFrontend.Core.Reports;

/// <summary>One part of the app a problem can be in, as offered on the first step of reporting one.</summary>
/// <param name="Title">What the player picks (and what the report says).</param>
/// <param name="Hint">A few words of what belongs there.</param>
/// <param name="NeedsEmulator">The player is asked which emulator (the next step), and that emulator's log is attached.</param>
public sealed record ReportArea(string Title, string Hint, bool NeedsEmulator = false);

/// <summary>The areas of the app a problem can be reported against.</summary>
public static class ReportAreas
{
    public static readonly ReportArea Emulator = new("An emulator", "A game won't start, closes, or plays wrongly", NeedsEmulator: true);
    public static readonly ReportArea Controller = new("Controller or input", "A pad isn't recognised or a button does the wrong thing");
    public static readonly ReportArea Other = new("Something else", "Anything that doesn't fit the others");

    public static IReadOnlyList<ReportArea> All { get; } =
    [
        Emulator,
        Controller,
        new("Connecting to my RomM server", "Signing in, or the library not loading"),
        new("Games, covers and downloads", "Browsing, searching, covers, or downloading a game"),
        new("Saves and resume points", "Saves, states and resuming a game"),
        new("Installing or updating", "The app, an emulator, or a game's updates"),
        new("Sound and music", "The soundtrack or sound effects"),
        new("Screens and display", "Layout, text, themes, or the window"),
        Other,
    ];
}
