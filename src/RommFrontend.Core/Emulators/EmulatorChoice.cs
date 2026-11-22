namespace RommFrontend.Core.Emulators;

/// <summary>An emulator, and for RetroArch the core, that can play a game: what the player picks from.</summary>
/// <param name="EmulatorId">The emulator's id in the catalog ("dolphin", "retroarch").</param>
/// <param name="Core">The libretro core (without extension) when the emulator is RetroArch; otherwise null.</param>
public sealed record EmulatorChoice(string EmulatorId, string? Core = null)
{
    /// <summary>How the choice is written in the settings: "dolphin", or "retroarch/picodrive_libretro".</summary>
    public string Key => Core is null ? EmulatorId : $"{EmulatorId}/{Core}";

    public static EmulatorChoice? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string[] parts = text.Trim().Split('/', 2);
        return parts[0].Length == 0 ? null : new(parts[0], parts.Length == 2 && parts[1].Length > 0 ? parts[1] : null);
    }
}

/// <summary>A choice that is valid for a platform on this system, with what the player sees.</summary>
/// <param name="Label">"Dolphin" or "RetroArch · PicoDrive".</param>
/// <param name="IsDefault">The one used when nothing is chosen.</param>
public sealed record EmulatorChoiceInfo(EmulatorChoice Choice, EmulatorDefinition Emulator, string Label, bool IsDefault);
