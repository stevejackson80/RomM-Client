using System.Diagnostics;
using System.Security.Cryptography;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Updates;

/// <summary>Downloads an update, checks it against the release's published checksums, and puts it in place.</summary>
public static class UpdateInstaller
{
    /// <summary>The checksum listed for a file in a release's SHA256SUMS.txt ("hash  name" per line), or null.</summary>
    public static string? ChecksumFor(string sums, string fileName)
    {
        foreach (string line in sums.Split('\n'))
        {
            string[] parts = line.Trim().Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].TrimStart('*').Trim().Equals(fileName, StringComparison.OrdinalIgnoreCase))
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    /// <summary>Said when a release gives nothing to check the download against.</summary>
    private const string NoChecksum = "This release has no checksum for the download, so it was not installed. Try again later.";

    public static string Sha256Of(string path)
    {
        using (FileStream f = File.OpenRead(path))
        {
            return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
        }
    }

    /// <summary>
    /// Downloads the package into <paramref name="folder"/> and returns its path. The release's checksums must name the file and
    /// match it; otherwise the download is deleted (or never started) and this throws.
    /// </summary>
    public static async Task<string> DownloadAsync(HttpClient http, UpdateInfo update, string folder, IProgress<(long done, long? total)>? progress, CancellationToken ct)
    {
        if (update.ChecksumsUrl is not { } sumsUrl) throw new InvalidDataException(NoChecksum);

        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Path.GetFileName(update.AssetName));
        using (HttpResponseMessage resp = await http.GetAsync(update.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await HttpDownload.CopyToFileAsync(resp, path, progress, ct);
        }

        string sums = await http.GetStringAsync(sumsUrl, ct);
        string? expected = ChecksumFor(sums, update.AssetName);
        if (expected is null || !Sha256Of(path).Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(path); } catch { }
            throw new InvalidDataException(expected is null ? NoChecksum : "The downloaded update does not match its published checksum, so it was not installed.");
        }
        return path;
    }

    /// <summary>
    /// The command line that makes the Windows installer upgrade this copy in place and start it again: the same folder, and
    /// as a portable install when this copy has no "installed.marker" (which only a normal install carries).
    /// </summary>
    public static string WindowsArguments(string appFolder, bool installedByInstaller) =>
        "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1" + (installedByInstaller ? "" : " /PORTABLE=1") + $" \"/DIR={appFolder.TrimEnd('\\', '/')}\"";

    /// <summary>Replaces the running AppImage with the new one (the running copy keeps working until it exits) and marks it executable.</summary>
    public static void ReplaceAppImage(string downloaded, string currentAppImage)
    {
        string staged = currentAppImage + ".update";
        File.Copy(downloaded, staged, overwrite: true);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(staged, File.GetUnixFileMode(staged) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        File.Move(staged, currentAppImage, overwrite: true);   // a rename: atomic on the same folder
        try { File.Delete(downloaded); } catch { }
    }

    /// <summary>What was done, for the message shown afterwards.</summary>
    public enum Outcome { WindowsInstallerStarted, AppImageReplaced, SavedForManualInstall }

    /// <summary>
    /// Puts a downloaded update in place. Windows: starts the installer (the caller then exits so it can replace the files).
    /// Linux AppImage: replaces the AppImage file and starts it (the caller then exits). Any other copy (for example a
    /// build run from source) cannot be replaced, so the file is simply kept and its place reported.
    /// </summary>
    public static Outcome Apply(string downloaded, bool linux, string appFolder, string? runningAppImage)
    {
        if (!linux)
        {
            bool installed = File.Exists(Path.Combine(appFolder, "installed.marker"));
            Process.Start(new ProcessStartInfo(downloaded, WindowsArguments(appFolder, installed)) { UseShellExecute = true });
            return Outcome.WindowsInstallerStarted;
        }
        if (!string.IsNullOrEmpty(runningAppImage) && File.Exists(runningAppImage))
        {
            ReplaceAppImage(downloaded, runningAppImage);
            Process.Start(new ProcessStartInfo(runningAppImage) { UseShellExecute = false });
            return Outcome.AppImageReplaced;
        }
        return Outcome.SavedForManualInstall;
    }
}
