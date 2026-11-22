namespace RommFrontend.Core.Emulators;

/// <summary>One emulator the program can play games with, as the player names it: a standalone emulator, or one RetroArch core.</summary>
/// <param name="Label">"Dolphin", "RetroArch · Genesis Plus GX".</param>
/// <param name="Emulator">The catalog entry that runs it (RetroArch for a core).</param>
/// <param name="Core">The libretro core (without extension) for a RetroArch entry; otherwise null.</param>
public sealed record EmulatorListing(string Label, EmulatorDefinition Emulator, string? Core = null);

/// <summary>
/// The one list of every emulator the program uses, built from the emulator catalog and the platform catalog, so a new emulator or
/// core appears everywhere (problem reports and so on) as soon as it is added there.
/// </summary>
public static class EmulatorList
{
    /// <summary>Standalone emulators first, then each RetroArch core, each group in alphabetical order.</summary>
    public static IReadOnlyList<EmulatorListing> All { get; } = Build();

    private static List<EmulatorListing> Build()
    {
        List<EmulatorListing> list = EmulatorCatalog.Standalone
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select(e => new EmulatorListing(e.Name, e))
            .ToList();
        list.AddRange(PlatformCatalog.RetroArchCoreOptions.Values.SelectMany(c => c).Distinct()
            .Select(core => new EmulatorListing($"{EmulatorCatalog.RetroArch.Name} · {PlatformCatalog.CoreLabel(core)}", EmulatorCatalog.RetroArch, core))
            .OrderBy(l => l.Label, StringComparer.OrdinalIgnoreCase));
        return list;
    }

    /// <summary>The entry for a label such as "RetroArch · Snes9x" or "Dolphin"; for a bare emulator name, its first entry.</summary>
    public static EmulatorListing? Find(string label) =>
        All.FirstOrDefault(l => string.Equals(l.Label, label, StringComparison.OrdinalIgnoreCase))
        ?? All.FirstOrDefault(l => label.StartsWith(l.Emulator.Name.Split(' ')[0], StringComparison.OrdinalIgnoreCase));
}
