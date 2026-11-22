namespace RommFrontend.Desktop.Views;

/// <summary>What the "Playing" screen shows about a game.</summary>
/// <param name="Game">The game's title.</param>
/// <param name="Emulator">What plays it ("RetroArch · Genesis Plus GX", "Dolphin").</param>
/// <param name="Chips">Short facts shown as chips under the title (platform, emulator, resume).</param>
/// <param name="TotalPlayed">"4h 20m", or "Not played".</param>
/// <param name="LastPlayed">"Yesterday", "3 days ago", "Never".</param>
public sealed record PlayingInfo(string Game, string Emulator, IReadOnlyList<string> Chips, string TotalPlayed, string LastPlayed);
