using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>Decides whether an emulator closing was a failure, and words the explanation shown to the player.</summary>
public static class EmulatorExit
{
    /// <summary>An emulator that closes sooner than this after starting did not really start the game.</summary>
    public static readonly TimeSpan QuickExit = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Null when the emulator closed normally (or the player stopped it). Otherwise the message for the player: it closed at
    /// once, or it reported an error, with whatever it printed and the likely reasons. A known <paramref name="reason"/> (see
    /// <see cref="EmulatorFailure"/>) is given in place of the list of likely ones.
    /// </summary>
    public static string? Describe(string emulator, int exitCode, TimeSpan ran, bool stoppedByPlayer, string output, string? reason = null)
    {
        if (stoppedByPlayer) return null;
        bool quick = ran < QuickExit;
        if (exitCode == 0 && !quick) return null;

        StringBuilder sb = new();
        if (exitCode != 0)
        {
            sb.Append(quick ? $"{emulator} stopped with an error straight after starting" : $"{emulator} stopped with an error after {Duration(ran)}");
            sb.Append($" (exit code {CodeText(exitCode)}).");
            if (Meaning(exitCode) is { } meaning) sb.Append(' ').Append(meaning);
        }
        else
        {
            sb.Append($"{emulator} closed again after {Duration(ran)}, before the game could start.");
        }

        if (reason is not null) sb.Append("\n\n").Append(reason);

        List<string> lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(6).ToList();
        if (lines.Count > 0)
        {
            string text = string.Join("\n", lines);
            if (text.Length > 900) text = text[^900..];
            sb.Append("\n\nIt said:\n").Append(text);
        }
        else if (reason is null)
        {
            sb.Append("\n\nIt did not say why.");
        }

        if (reason is null)
            sb.Append("\n\nCommon causes: the game file is damaged or not supported by this emulator, a BIOS or firmware file is missing, " +
                      "or an emulator option or text argument for this game is wrong (check the game's Options). Another emulator may be worth trying for this platform.");
        return sb.ToString();
    }

    private static string Duration(TimeSpan t) => t.TotalSeconds < 1.5 ? "a moment" : $"{Math.Round(t.TotalSeconds)} seconds";

    private static string CodeText(int code) => code is < -1000 or > 65535 ? $"0x{code:X8}" : code.ToString();

    private static string? Meaning(int code) => unchecked((uint)code) switch
    {
        0xC0000135 => "Windows could not find a library it needs (a missing runtime such as the Visual C++ redistributable is the usual cause).",
        0xC000007B => "Windows could not load one of its files (a 32-bit and 64-bit mix-up, or a damaged runtime).",
        0xC0000005 => "It crashed (access violation).",
        0xC0000409 => "It crashed (stack check failed).",
        0xC0000142 => "Windows could not start one of its libraries.",
        _ => null,
    };
}
