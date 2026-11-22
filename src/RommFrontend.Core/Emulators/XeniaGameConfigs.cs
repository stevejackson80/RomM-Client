using System.IO.Compression;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Community-tuned Xenia settings per game, the same set Xenia Manager downloads (xenia-manager/optimized-settings).
/// Xenia Canary loads <c>config/&lt;TitleID&gt;.config.toml</c> by itself when a game with that title ID starts, so
/// the files only need to be in place; no title ID has to be read from the game here.
/// </summary>
public static class XeniaGameConfigs
{
    public const string ArchiveUrl = "https://github.com/xenia-manager/optimized-settings/archive/refs/heads/main.zip";
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    private const string StampFile = ".optimized-settings";

    /// <summary>First line of every file we write. A file without it was edited or created by the player, so it is never replaced.</summary>
    public const string ManagedHeader = "# Optimized settings from xenia-manager/optimized-settings (managed by RomM Frontend; delete this line to keep your own edits)";

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        HttpClient h = new() { Timeout = TimeSpan.FromSeconds(30) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend/1.0");
        return h;
    }

    /// <summary>True when the settings were never fetched, or were fetched longer ago than <see cref="MaxAge"/>.</summary>
    public static bool IsStale(string configDir, DateTime nowUtc)
    {
        string stamp = Path.Combine(configDir, StampFile);
        return !File.Exists(stamp) || nowUtc - File.GetLastWriteTimeUtc(stamp) > MaxAge;
    }

    /// <summary>
    /// Refreshes the settings if they are missing or a week old. Best effort: with no internet the existing files stay
    /// and the game still starts. Returns how many files were written.
    /// </summary>
    public static async Task<int> EnsureAsync(string configDir, CancellationToken ct,
        Func<CancellationToken, Task<Stream>>? open = null, DateTime? nowUtc = null)
    {
        DateTime now = nowUtc ?? DateTime.UtcNow;
        if (!IsStale(configDir, now)) return 0;
        try
        {
            await using (Stream stream = open is null
                ? await Http.GetStreamAsync(ArchiveUrl, ct)
                : await open(ct))
            {
                int written = Extract(stream, configDir);
                Directory.CreateDirectory(configDir);
                string stamp = Path.Combine(configDir, StampFile);
                File.WriteAllText(stamp, now.ToString("o"));
                File.SetLastWriteTimeUtc(stamp, now);
                return written;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException or UnauthorizedAccessException)
        {
            return 0; // offline or GitHub unavailable: play with what is there
        }
    }

    /// <summary>
    /// Copies <c>settings/&lt;TitleID&gt;.toml</c> from the repository archive to <c>&lt;TitleID&gt;.config.toml</c>.
    /// Files the player has edited (no managed header) are left alone.
    /// </summary>
    public static int Extract(Stream zip, string configDir)
    {
        Directory.CreateDirectory(configDir);
        int written = 0;
        using (ZipArchive archive = new(zip, ZipArchiveMode.Read, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string[] parts = entry.FullName.Split('/');
                // <repo>-main/settings/<TITLEID>.toml
                if (parts.Length != 3 || parts[1] != "settings" || !parts[2].EndsWith(".toml", StringComparison.OrdinalIgnoreCase)) continue;
                string titleId = Path.GetFileNameWithoutExtension(parts[2]).ToUpperInvariant();
                if (!IsTitleId(titleId)) continue; // only 8 hex digits: nothing else can become a file name here

                using (StreamReader reader = new(entry.Open(), Encoding.UTF8))
                {
                    string body = reader.ReadToEnd();
                    string dest = Path.Combine(configDir, titleId + ".config.toml");
                    if (File.Exists(dest) && !IsManaged(dest)) continue;
                    File.WriteAllText(dest, ManagedHeader + "\n" + body.TrimStart('﻿'), new UTF8Encoding(false));
                    written++;
                }
            }
            return written;
        }
    }

    public static bool IsTitleId(string s) => s.Length == 8 && s.All(Uri.IsHexDigit);

    private static bool IsManaged(string file)
    {
        try
        {
            using (StreamReader r = new(file))
            {
                return r.ReadLine() == ManagedHeader;
            }
        }
        catch (IOException) { return false; }
    }
}
