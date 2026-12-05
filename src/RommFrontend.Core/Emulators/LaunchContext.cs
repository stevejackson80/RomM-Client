using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>Everything an emulator's setup and command line need to know about one launch: the game, the install folder, the pad and the system.</summary>
public sealed class LaunchContext
{
    public required string RomPath { get; init; }
    /// <summary>The system the emulator is running on (defaults to this one).</summary>
    public EmulatorHost Host { get; init; } = EmulatorHost.Current;
    public required string InstallDir { get; init; }
    public required string ExePath { get; init; }
    public required string PlatformSlug { get; init; }
    /// <summary>
    /// The core's real path, never shortened, so its name gives the save folders, server identity and firmware folder. Only RetroArch's command
    /// line gets the short 8.3 form (see <see cref="EmulatorCatalog.RetroArch"/>'s BuildArguments).
    /// </summary>
    public string? CorePath { get; init; }
    /// <summary>The RomM id of the game being launched (0 when unknown); keeps each game's saves apart.</summary>
    public int RomId { get; init; }
    /// <summary>The game's name as RomM has it (its file name without the extension), when known: what a state is named after on the server.</summary>
    public string? GameName { get; init; }
    /// <summary>Name to use for emulators that need a player profile (the server login name, tidied up as needed).</summary>
    public string? PlayerName { get; init; }
    public required IReadOnlyList<string> BiosFiles { get; init; }
    public required AppPaths Paths { get; init; }
    /// <summary>The controller connected when the game was started, if any (for emulators that must be told which one to read).</summary>
    public GamepadInfo? Gamepad { get; init; }
    /// <summary>The gamepad control for each control of the platform's controller (slot id to control), as the player set it up for this pad; empty = every default.</summary>
    public IReadOnlyDictionary<string, Controllers.PadControl> Controls { get; init; } = new Dictionary<string, Controllers.PadControl>();
    /// <summary>True when the player changed any of <see cref="Controls"/> from the default for this pad and platform.</summary>
    public bool ControlsCustomised { get; init; }
    /// <summary>The switches of the platform's controller the player has turned on (see <c>ControllerToggle</c>), by id.</summary>
    public IReadOnlySet<string> Toggles { get; init; } = new HashSet<string>();
    /// <summary>True when the last game for this emulator and platform was started with changed controls and this one has none: the emulator's own files still hold the old ones, so every control is written again.</summary>
    public bool ControlsRestore { get; init; }
    /// <summary>Whether this game keeps a resume point (loads one when it starts, saves one when it closes): the player's choice, when the emulator can do it.</summary>
    public bool ResumeEnabled { get; init; } = true;
    /// <summary>How the player wants this Wii game's pointer driven (a per-game choice).</summary>
    public WiiPointerMode WiiPointer { get; init; }
    /// <summary>Environment variables every process this app starts for the emulator needs (on Linux, where its settings and data go).</summary>
    public IReadOnlyDictionary<string, string> ProcessEnvironment { get; init; } = new Dictionary<string, string>();
}
