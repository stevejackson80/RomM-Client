using System.Globalization;

namespace RommFrontend.Core.Emulators;

/// <summary>An installed emulator (or RetroArch core) that has a newer build than the one installed.</summary>
/// <param name="Key">The emulator's id, or "retroarch/&lt;core&gt;" for a core: what its install is recorded under.</param>
/// <param name="Core">The RetroArch core, or null for the emulator itself.</param>
/// <param name="Build">The newer build to download.</param>
/// <param name="InstalledAt">When the installed one was put there.</param>
/// <param name="InstalledVersion">The version installed, when it is known.</param>
public sealed record EmulatorUpdate(string Key, EmulatorDefinition Emulator, string? Core, LatestBuild Build, DateTimeOffset InstalledAt, string? InstalledVersion = null)
{
    /// <summary>What the player calls it: "DuckStation", or "RetroArch core: gambatte".</summary>
    public string Name => Core is null ? Emulator.Name : $"{Emulator.Name} core: {CoreName(Core)}";

    /// <summary>The newer build in words: the version (and the one it replaces, when known) and its date.</summary>
    public string Detail => string.Join(" · ", new[]
    {
        InstalledVersion is { Length: > 0 } old && Build.Label is { Length: > 0 } now && old != now ? old + " \u2192 " + now : Build.Label,
        Build.Published is { } p ? p.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : null,
    }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>"gambatte_libretro" as "gambatte".</summary>
    public static string CoreName(string core) => core.EndsWith("_libretro", StringComparison.Ordinal) ? core[..^"_libretro".Length] : core;
}
