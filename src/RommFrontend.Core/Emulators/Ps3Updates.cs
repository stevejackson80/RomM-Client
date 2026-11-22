using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Emulators;

/// <summary>One update (patch) Sony offers for a PlayStation 3 game.</summary>
public sealed record Ps3Patch(string Version, long Size, string Sha1, string Url, RommRomFile? ServerFile = null)
{
    /// <summary>The update's file name: what Sony serves it as, or what it is called on the RomM server.</summary>
    public string FileName => ServerFile?.FileName ?? Path.GetFileName(new Uri(Url).LocalPath);
}

/// <summary>What Sony's servers have for a game, set against what RPCS3 already has installed.</summary>
public sealed record Ps3UpdateStatus(string TitleId, string? InstalledVersion, IReadOnlyList<Ps3Patch> Patches)
{
    /// <summary>The newest version Sony has.</summary>
    public Ps3Patch? Latest => Patches.Count == 0 ? null : Patches.MaxBy(p => Ps3Updates.VersionNumber(p.Version));

    /// <summary>
    /// The updates to install, oldest first. Sony's updates build on each other (RPCS3 refuses 02.51 unless 02.50 is already
    /// installed), so every update newer than the installed version is needed, in order.
    /// </summary>
    public IReadOnlyList<Ps3Patch> Pending => Patches
        .Where(p => Ps3Updates.VersionNumber(p.Version) > Ps3Updates.VersionNumber(InstalledVersion))
        .OrderBy(p => Ps3Updates.VersionNumber(p.Version)).ToList();

    public bool UpdateAvailable => Pending.Count > 0;

    /// <summary>The total download for <see cref="Pending"/>.</summary>
    public long PendingBytes => Pending.Sum(p => p.Size);
}

/// <summary>
/// Game updates for the PlayStation 3. Sony publishes a small XML list of updates per game (the same list a real console and
/// tools such as Rusty-PSN use); an update is a <c>.pkg</c> file that RPCS3 installs into its own hard disk. This reads the
/// list, downloads the updates with the checksum Sony gives, and has RPCS3 install it with no windows.
/// </summary>
public static class Ps3Updates
{
    /// <summary>Where Sony lists a game's updates.</summary>
    public static string InfoUrl(string titleId) => $"https://a0.ww.np.dl.playstation.net/tpl/np/{titleId}/{titleId}-ver.xml";

    /// <summary>
    /// A client for Sony's update servers. Their certificate does not pass the usual checks (the list is served over HTTPS only,
    /// and the plain HTTP address refuses requests), so a bad certificate is accepted for <c>*.playstation.net</c> and nowhere
    /// else. The updates are checked against the checksum in the list as well.
    /// </summary>
    public static HttpClient CreateHttpClient()
    {
        SocketsHttpHandler handler = new();
        handler.SslOptions.RemoteCertificateValidationCallback = (sender, _, _, errors) =>
            errors == System.Net.Security.SslPolicyErrors.None ||
            (sender is System.Net.Security.SslStream { TargetHostName: { } host } && host.EndsWith(".playstation.net", StringComparison.OrdinalIgnoreCase));
        HttpClient http = new(handler) { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend/1.0");
        return http;
    }

    /// <summary>"02.51" as a number to compare ("02.50" is older than "02.51", and "01.05" is older than "02.00").</summary>
    internal static double VersionNumber(string? version) =>
        double.TryParse(version, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

    /// <summary>
    /// The version an update file brings, from its name ("...-A0251-V0100-PE.pkg" is 02.51: the A is the game's version), or null
    /// when the name doesn't say. Sony's own file names carry it, and uploads keep those names.
    /// </summary>
    public static string? VersionFromFileName(string fileName)
    {
        Match m = System.Text.RegularExpressions.Regex.Match(fileName, @"-A(\d{2})(\d{2})-", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return m.Success ? $"{m.Groups[1].Value}.{m.Groups[2].Value}" : null;
    }

    /// <summary>
    /// Sony's updates together with the ones kept on the RomM server, one entry per version. Where the server holds a version, its
    /// copy is used (Sony's checksum, when known, still checks it); a version only the server has is listed too, so a game can be
    /// updated with Sony out of reach.
    /// </summary>
    public static List<Ps3Patch> Merge(IEnumerable<Ps3Patch> sony, IEnumerable<RommRomFile> serverFiles)
    {
        Dictionary<string, Ps3Patch> byVersion = sony.ToDictionary(p => p.Version);
        foreach (RommRomFile file in serverFiles)
        {
            if (VersionFromFileName(file.FileName) is not { } version) continue;
            byVersion[version] = byVersion.TryGetValue(version, out Ps3Patch? known)
                ? known with { ServerFile = file }
                : new Ps3Patch(version, file.FileSizeBytes, "", "", file);
        }
        return byVersion.Values.OrderBy(p => VersionNumber(p.Version)).ToList();
    }

    /// <summary>The updates in Sony's list. An empty answer, "Not found" or an error document all mean there are none.</summary>
    public static List<Ps3Patch> ParsePatches(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml) || !xml.TrimStart().StartsWith('<')) return [];
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (System.Xml.XmlException) { return []; }

        List<Ps3Patch> patches = new();
        foreach (XElement package in doc.Descendants("package"))
        {
            string? version = (string?)package.Attribute("version");
            string? url = (string?)package.Attribute("url");
            string? sha1 = (string?)package.Attribute("sha1sum");
            if (string.IsNullOrEmpty(version) || string.IsNullOrEmpty(url) || string.IsNullOrEmpty(sha1)) continue;
            _ = long.TryParse((string?)package.Attribute("size"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long size);
            patches.Add(new Ps3Patch(version, size, sha1, url));
        }
        return patches.OrderBy(p => VersionNumber(p.Version)).ToList();
    }

    /// <summary>Asks Sony what updates a game has. Throws <see cref="RommApiException"/> if the server can't be reached.</summary>
    public static async Task<List<Ps3Patch>> QueryAsync(HttpClient http, string titleId, CancellationToken ct)
    {
        try
        {
            using (HttpResponseMessage response = await http.GetAsync(InfoUrl(titleId), ct))
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return [];
                response.EnsureSuccessStatusCode();
                return ParsePatches(await response.Content.ReadAsStringAsync(ct));
            }
        }
        catch (HttpRequestException ex)
        {
            throw new RommApiException("Couldn't reach Sony's update server: " + ex.Message);
        }
    }

    /// <summary>
    /// The version RPCS3 has for a game: the newest of what the game came with and what an installed update brought. RPCS3 keeps
    /// an installed update's PARAM.SFO in <c>dev_hdd0/game/&lt;title id&gt;</c>.
    /// </summary>
    public static string? InstalledVersion(string rpcs3Dir, string titleId, string? discVersion)
    {
        string? patched = null;
        string sfo = Path.Combine(rpcs3Dir, "dev_hdd0", "game", titleId, "PARAM.SFO");
        if (File.Exists(sfo)) patched = Sfo.ReadString(sfo, "APP_VER");
        return VersionNumber(patched) > VersionNumber(discVersion) ? patched : discVersion ?? patched;
    }

    /// <summary>
    /// Whether a downloaded update is complete: Sony's checksum is the SHA-1 of the file without its last 32 bytes (a trailer the
    /// file itself carries).
    /// </summary>
    public static bool IsIntact(string file, string sha1)
    {
        const int Trailer = 0x20;
        long length = new FileInfo(file).Length;
        if (length <= Trailer) return false;
        using (FileStream stream = File.OpenRead(file))
        {
            using (IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1))
            {
                byte[] buffer = new byte[1 << 20];
                long left = length - Trailer;
                while (left > 0)
                {
                    int read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                    if (read == 0) return false;
                    hash.AppendData(buffer, 0, read);
                    left -= read;
                }
                return Convert.ToHexString(hash.GetHashAndReset()).Equals(sha1, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>Downloads one update to <paramref name="file"/> and checks it. A damaged download is deleted and reported.</summary>
    public static async Task DownloadAsync(HttpClient http, Ps3Patch patch, string file, IProgress<(long done, long? total)>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            using (HttpResponseMessage response = await http.GetAsync(patch.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                await HttpDownload.CopyToFileAsync(response, file, progress, ct);
            }
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException("The update could not be downloaded from Sony: " + ex.Message);
        }
        if (!await Task.Run(() => IsIntact(file, patch.Sha1), ct))
        {
            File.Delete(file);
            throw new InvalidOperationException("The downloaded update did not match Sony's checksum, so it was thrown away. Try again.");
        }
    }

    /// <summary>
    /// Has RPCS3 install an update (<c>--headless --installpkg</c>: no windows, nothing to click). Success is judged by the version
    /// RPCS3 then has, not by the exit code, as with the firmware.
    /// </summary>
    public static async Task InstallAsync(LaunchContext ctx, string pkg, string titleId, Ps3Patch patch, string? discVersion, CancellationToken ct, TimeSpan? timeout = null)
    {
        ProcessStartInfo psi = new(ctx.ExePath) { WorkingDirectory = ctx.InstallDir, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("--headless");
        psi.ArgumentList.Add("--installpkg");
        psi.ArgumentList.Add(pkg);
        foreach ((string? key, string? value) in ctx.ProcessEnvironment) psi.Environment[key] = value;
        using (Process process = Process.Start(psi) ?? throw new InvalidOperationException("RPCS3 could not be started to install the update."))
        {

            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(timeout ?? TimeSpan.FromMinutes(10));
                try { await process.WaitForExitAsync(limit.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                    throw new InvalidOperationException("Installing the update took too long and was stopped. Try again.");
                }
                catch (OperationCanceledException)
                {
                    try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                    throw;
                }

                string? now = InstalledVersion(ctx.InstallDir, titleId, discVersion);
                if (VersionNumber(now) < VersionNumber(patch.Version))
                    throw new InvalidOperationException($"RPCS3 could not install the update (version {patch.Version}). Its own log (log/RPCS3.log in its folder) says why.");
            }
        }
    }
}
