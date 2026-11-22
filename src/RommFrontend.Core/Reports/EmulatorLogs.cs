using System.Text;

namespace RommFrontend.Core.Reports;

/// <summary>
/// What an emulator printed the last time the app ran it (kept in memory, see <see cref="Remember"/>), and the log files it left in
/// its own folder, for a problem report. Both are only ever sent if the player agrees, after seeing them.
/// </summary>
public sealed class EmulatorLogs
{
    private readonly Dictionary<string, string> _lastOutput = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    /// <summary>Keeps the last lines an emulator printed when it closed.</summary>
    public void Remember(string emulatorId, string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return;
        lock (_gate) _lastOutput[emulatorId] = output.Trim();
    }

    /// <summary>What the emulator printed last time it ran (empty if nothing was kept).</summary>
    public string LastOutput(string emulatorId)
    {
        lock (_gate) return _lastOutput.GetValueOrDefault(emulatorId) ?? "";
    }

    /// <summary>A log file found in an emulator's folder: its path inside the folder and the end of its text.</summary>
    public sealed record LogFile(string Name, string Text);

    /// <summary>How recently a log must have been written to be of use.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromDays(14);

    /// <summary>
    /// The newest log files under an emulator's install folder (names such as <c>emulog.txt</c>, <c>dolphin.log</c> or
    /// <c>RPCS3.log</c>), the last <paramref name="tailBytes"/> of each. Looking is limited to a few folders deep and a few files; with <paramref name="since"/>, only logs written at or after that time.
    /// </summary>
    public static IReadOnlyList<LogFile> Find(string installDir, int files = 2, int tailBytes = 5_000, DateTime? now = null, DateTime? since = null)
    {
        if (!Directory.Exists(installDir)) return [];
        DateTime cutoff = (now ?? DateTime.UtcNow) - Fresh;
        EnumerationOptions options = new() { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        List<(string Path, DateTime Written)> found = new();
        foreach (string path in Directory.EnumerateFiles(installDir, "*", options))
        {
            string name = Path.GetFileName(path);
            if (!LooksLikeLog(name)) continue;
            FileInfo info = new(path);
            if (info.Length == 0 || info.LastWriteTimeUtc < cutoff || (since is { } s && info.LastWriteTimeUtc < s)) continue;
            found.Add((path, info.LastWriteTimeUtc));
        }
        List<LogFile> result = new();
        foreach ((string? path, DateTime _) in found.OrderByDescending(f => f.Written).Take(files))
            if (ReadTail(path, tailBytes) is { Length: > 0 } text) result.Add(new LogFile(Path.GetRelativePath(installDir, path), text));
        return result;
    }

    internal static bool LooksLikeLog(string fileName)
    {
        string name = fileName.ToLowerInvariant();
        return name.EndsWith(".log", StringComparison.Ordinal) || name.EndsWith("log.txt", StringComparison.Ordinal)
            || name.EndsWith("_log.txt", StringComparison.Ordinal) || name.StartsWith("emulog", StringComparison.Ordinal);
    }

    private static string ReadTail(string path, int bytes)
    {
        try
        {
            using (FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long start = Math.Max(0, stream.Length - bytes);
                stream.Seek(start, SeekOrigin.Begin);
                byte[] buffer = new byte[stream.Length - start];
                stream.ReadExactly(buffer);
                string text = Encoding.UTF8.GetString(buffer).Replace("\r\n", "\n");
                if (start > 0 && text.IndexOf('\n') is int cut and >= 0) text = text[(cut + 1)..];   // start on a whole line
                return text.Trim();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }
}
