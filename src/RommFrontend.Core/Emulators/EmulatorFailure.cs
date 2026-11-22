using System.Text;
using System.Text.RegularExpressions;
using RommFrontend.Core.Reports;

namespace RommFrontend.Core.Emulators;

/// <summary>What was found out about why an emulator stopped.</summary>
/// <param name="Reason">A sentence or two in plain words when the cause is known (null when it is not).</param>
/// <param name="Output">The lines the emulator printed, or that it wrote in its log, which point at the cause.</param>
public sealed record FailureFinding(string? Reason, string Output);

/// <summary>
/// Works out why an emulator stopped straight away. Most print nothing the app can see, but every one writes a log (RetroArch's is
/// asked for in the launch arguments, the rest keep their own), so the lines in it that report an error are looked up and shown.
/// A missing ROM file in MAME is explained in words.
/// </summary>
public static partial class EmulatorFailure
{
    private const int MaxLines = 6;
    private const int MaxLineLength = 220;
    private const int FilesNamed = 6;

    /// <summary>
    /// The finding for an emulator that has just closed: what it printed, plus the error lines in the logs it wrote since
    /// <paramref name="startedUtc"/> in <paramref name="installDir"/>.
    /// </summary>
    public static FailureFinding Investigate(string installDir, DateTime startedUtc, string output)
    {
        IReadOnlyList<EmulatorLogs.LogFile> logs = EmulatorLogs.Find(installDir, files: 3, tailBytes: 40_000, since: startedUtc - TimeSpan.FromSeconds(10));
        string logText = string.Join("\n", logs.Select(l => l.Text));
        return Interpret(output, logText);
    }

    /// <summary>The finding for what an emulator printed and what its fresh logs say (separate from the file reading, for testing).</summary>
    public static FailureFinding Interpret(string output, string logText)
    {
        string? romReason = MissingRomReason(logText);
        string? reason = romReason ?? MissingBiosReason(logText);
        List<string> lines = new();
        foreach (string? line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l.Length > 0))
            lines.Add(Clip(line));
        if (lines.Count == 0 && romReason is null)   // a missing ROM file is said in full by its reason; the other lines add something
            lines.AddRange(ErrorLines(logText).TakeLast(MaxLines));
        return new FailureFinding(reason, string.Join("\n", lines));
    }

    /// <summary>The lines of a log that report an error, leaving out the ones every start prints that mean nothing.</summary>
    internal static IEnumerable<string> ErrorLines(string logText)
    {
        HashSet<string> seen = new();
        foreach (string raw in logText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (line.Length == 0 || Noise().IsMatch(line) || !Trouble().IsMatch(line)) continue;
            if (seen.Add(line)) yield return Clip(line);
        }
    }

    /// <summary>
    /// MAME 2003-Plus lists each ROM file it could not find as "[MAME 2003+] name  NOT FOUND". That means the game's ZIP is incomplete or is
    /// from a different version of MAME than the core wants, which is said in words with the names of the files.
    /// </summary>
    internal static string? MissingRomReason(string logText)
    {
        List<string> names = MissingRom().Matches(logText).Select(m => m.Groups[1].Value.Trim()).Where(n => n.Length > 0).Distinct().ToList();
        if (names.Count == 0) return null;
        StringBuilder sb = new();
        sb.Append(names.Count == 1 ? "The game's ROM set is missing 1 file" : $"The game's ROM set is missing {names.Count} files");
        sb.Append(" that MAME 2003-Plus needs: ").Append(string.Join(", ", names.Take(FilesNamed)));
        if (names.Count > FilesNamed) sb.Append($" and {names.Count - FilesNamed} more");
        sb.Append(". The ZIP is probably from a different version of MAME than this core wants (a MAME 0.78 set, or one made for MAME 2003-Plus, " +
                  "ideally Full Non-Merged), or part of it is missing.");
        return sb.ToString();
    }

    /// <summary>
    /// A core saying it found no BIOS (Opera: "no BIOS ROM found"; others: "BIOS ... not found" or "missing"): the firmware has to be on the
    /// RomM server, for the platform, which is said in words.
    /// </summary>
    internal static string? MissingBiosReason(string logText) =>
        MissingBios().IsMatch(logText)
            ? "A BIOS or firmware file this system needs was not found. Add it as firmware on this platform in your RomM server (the platforms page on the website lists the files each system needs), sync, and try again."
            : null;

    private static string Clip(string line) => line.Length <= MaxLineLength ? line : line[..MaxLineLength] + "…";

    [GeneratedRegex(@"\[MAME 2003\+\]\s+(\S.*?)\s+NOT FOUND\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex MissingRom();

    [GeneratedRegex(@"\bno\s+(\w+\s+)?bios\b|\bbios\b[^\n]*\b(not found|missing|could not|couldn't|failed to load|required)\b|\b(missing|required|need(ed|s)?)\b[^\n]*\bbios\b|\bfirmware\b[^\n]*\b(not found|missing)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MissingBios();

    [GeneratedRegex(@"\b(error|errors|fail|failed|failure|missing|not found|cannot|can't|couldn't|could not|unable|invalid|fatal|critical|crash|crashed|exception|abort|no such file)\b|\bE\[|\bERR\b", RegexOptions.IgnoreCase)]
    private static partial Regex Trouble();

    // Lines that report an "error" on every start and mean nothing: RetroArch asking a core for an option it does not have, and a pad
    // that has no rumble motor.
    [GeneratedRegex(@"GET_VARIABLE|haptic|SDL_SYS_Haptic", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();
}
