using System.IO.Compression;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>Something wrong with a piece of downloadable content that was not installed because of it.</summary>
/// <param name="File">The file it came in (as the server names it).</param>
/// <param name="Reason">What is wrong, as a phrase that follows the file name ("is for another game: ...").</param>
public sealed record DlcProblem(string File, string Reason);

/// <summary>What putting a game's downloadable content in place did.</summary>
/// <param name="Installed">How many pieces were installed now.</param>
/// <param name="AlreadyThere">How many were already installed from before.</param>
/// <param name="Problems">Pieces that could not be installed, which the player has not been told about before.</param>
public sealed record DlcInstallResult(int Installed, int AlreadyThere, IReadOnlyList<DlcProblem> Problems)
{
    /// <summary>The words to show the player for the problems, or null when there are none.</summary>
    public string? ProblemText() => Problems.Count == 0 ? null :
        string.Join("\n\n", Problems.Select(p => $"{p.File} {p.Reason}.")) +
        "\n\nThe game starts without " + (Problems.Count == 1 ? "it" : "them") + ". Check the file on your RomM server (it may be damaged, or kept with the wrong game).";
}

/// <summary>
/// Downloadable content for Xbox 360 games in Xenia Canary. RomM keeps it in the game's dlc folder, usually as ZIP files each holding a
/// package (an STFS file named by its content ID, in folders such as 4D5307D1/00000002). Xenia has no way to be told about a package
/// from outside, so this does what its "Install Content" menu does: it unpacks the package into
/// <c>content/0000000000000000/&lt;title&gt;/00000002/&lt;package name&gt;/</c> and writes a small header file beside it
/// (<c>Headers/00000002/&lt;package name&gt;.header</c>). A package is checked first (see <see cref="StfsPackage.Verify"/>), must be
/// downloadable content, and must be for this game; one that is not is left out, and the player is told once.
/// </summary>
public static class XeniaDlc
{
    /// <summary>The "marketplace content" content type, which is what downloadable content is.</summary>
    public const uint MarketplaceContent = 2;

    private const string CheckedFile = ".xenia-dlc-reported";
    private const int HeaderFileLength = 0x14C;

    /// <summary>The hook <see cref="EmulatorDefinition.InstallDlc"/> runs for Xenia.</summary>
    public static Task<DlcInstallResult?> InstallAsync(LaunchContext ctx, string dlcDir, CancellationToken ct) =>
        Task.Run<DlcInstallResult?>(() => Install(Path.Combine(ctx.InstallDir, "content"), dlcDir, () => XboxDiscImage.TryReadTitleId(ctx.RomPath), ct), ct);

    /// <summary>Installs what is in <paramref name="dlcDir"/>. <paramref name="gameTitleId"/> is asked for only when something is to be installed.</summary>
    public static DlcInstallResult Install(string contentRoot, string dlcDir, Func<uint?> gameTitleId, CancellationToken ct = default)
    {
        var problems = new List<DlcProblem>();
        var installed = 0;
        var already = 0;
        if (!Directory.Exists(dlcDir)) return new DlcInstallResult(0, 0, problems);

        var reported = LoadReported(dlcDir);
        var reportedNow = false;
        uint? title = null;
        var titleKnown = false;
        uint? GameTitle()
        {
            if (!titleKnown) { title = gameTitleId(); titleKnown = true; }
            return title;
        }

        void Report(string file, string key, string reason)
        {
            if (reported.Contains(key)) return;    // the player was told about this one before
            problems.Add(new DlcProblem(file, reason));
            reported.Add(key);
            reportedNow = true;
        }

        foreach (var path in Directory.EnumerateFiles(dlcDir, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            if (name.StartsWith('.')) continue;                       // this folder's own notes and half-done work
            var shown = Path.GetRelativePath(dlcDir, path).Replace('\\', '/');
            var size = new FileInfo(path).Length;
            var isZip = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

            try
            {
                if (isZip)
                {
                    using var zip = ZipFile.OpenRead(path);
                    var packages = 0;
                    foreach (var entry in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;   // a folder
                        using (var peek = entry.Open())
                        {
                            var start = new byte[StfsPackage.StartLength];
                            if (ReadFully(peek, start) < start.Length || StfsPackage.ReadHeader(start) is null) continue;
                        }
                        packages++;
                        Handle(entry.Name, entry.Length, $"{shown}|{entry.FullName}|{size}", shown, () => entry.Open());
                    }
                    if (packages == 0) Report(shown, $"{shown}|{size}|none", "has no Xbox 360 content package in it");
                }
                else
                {
                    using var peek = File.OpenRead(path);
                    var start = new byte[StfsPackage.StartLength];
                    if (ReadFully(peek, start) < start.Length || StfsPackage.ReadHeader(start) is null) continue;   // not content: ignored
                    Handle(name, size, $"{shown}|{size}", shown, () => File.OpenRead(path));
                }
            }
            catch (InvalidDataException) { Report(shown, $"{shown}|{size}|zip", "is not a ZIP file that can be read (it may be damaged)"); }
        }

        if (reportedNow) SaveReported(dlcDir, reported);
        return new DlcInstallResult(installed, already, problems);

        void Handle(string packageName, long packageSize, string key, string shownName, Func<Stream> open)
        {
            ct.ThrowIfCancellationRequested();
            if (reported.Contains(key)) return;
            if (!SafeName(packageName)) { Report(shownName, key, $"has a package with a name that can't be used ({packageName})"); return; }

            // The first bytes say where it belongs, and whether it was installed before (then nothing more is read).
            var head = new byte[StfsPackage.StartLength];
            using (var s = open()) { if (ReadFully(s, head) < head.Length) { Report(shownName, key, "ends before its header is complete"); return; } }
            var info = StfsPackage.ReadHeader(head)!;
            var target = Target(contentRoot, info.TitleId, packageName);
            if (Directory.Exists(target.Folder) && File.Exists(target.Header)) { already++; return; }

            if (info.ContentType != MarketplaceContent)
            {
                Report(shownName, key, $"is not downloadable content (it is content type {info.ContentType:X8}; only downloadable content is installed)");
                return;
            }
            if (GameTitle() is { } game && game != info.TitleId)
            {
                Report(shownName, key, $"is for another game: it belongs to {Describe(info)} ({info.TitleId:X8}), and this game is {game:X8}");
                return;
            }

            // Copy it to a file first: it is read in many places, and a ZIP's stream cannot be.
            var temp = Path.Combine(dlcDir, ".extracting-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var input = open())
                using (var output = File.Create(temp)) input.CopyTo(output);
                using var file = File.OpenRead(temp);
                var package = StfsPackage.Open(file, out var openProblem);
                if (package is null) { Report(shownName, key, openProblem ?? "is not an Xbox 360 package"); return; }
                var found = package.Verify(ct);
                if (found.Count > 0) { Report(shownName, key, found[0]); return; }

                var staging = target.Folder + ".installing";
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                try
                {
                    package.ExtractTo(staging, ct);
                    Directory.CreateDirectory(Path.GetDirectoryName(target.Folder)!);
                    if (Directory.Exists(target.Folder)) Directory.Delete(target.Folder, true);
                    Directory.Move(staging, target.Folder);
                }
                catch (InvalidDataException ex)
                {
                    if (Directory.Exists(staging)) Directory.Delete(staging, true);
                    Report(shownName, key, "can't be unpacked: " + ex.Message.TrimEnd('.').ToLowerInvariant());
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target.Header)!);
                File.WriteAllBytes(target.Header, HeaderFile(package.Info, packageName));
                installed++;
            }
            finally { try { File.Delete(temp); } catch (IOException) { } }
        }
    }

    private static string Describe(StfsHeaderInfo info) => info.TitleName.Length > 0 ? info.TitleName : "another game";

    /// <summary>Where Xenia keeps an installed package and its header file. Downloadable content is shared by every profile, so it is under user 0.</summary>
    public static (string Folder, string Header) Target(string contentRoot, uint titleId, string packageName)
    {
        var title = Path.Combine(contentRoot, "0000000000000000", titleId.ToString("X8"));
        return (Path.Combine(title, MarketplaceContent.ToString("X8"), packageName),
                Path.Combine(title, "Headers", MarketplaceContent.ToString("X8"), packageName + ".header"));
    }

    /// <summary>
    /// The header file Xenia writes beside an installed package (332 bytes, as written by its Install Content): a 1, the content type, the
    /// display name in UTF-16 (big-endian) from byte 8, the package's file name in ASCII from byte 0x108, and the title ID at 0x140.
    /// </summary>
    public static byte[] HeaderFile(StfsHeaderInfo info, string packageName)
    {
        var bytes = new byte[HeaderFileLength];
        WriteBigEndian(bytes, 0, 1);
        WriteBigEndian(bytes, 4, info.ContentType);
        var name = Encoding.BigEndianUnicode.GetBytes(info.DisplayName);
        Array.Copy(name, 0, bytes, 8, Math.Min(name.Length, 0x80));
        var file = Encoding.ASCII.GetBytes(packageName);
        Array.Copy(file, 0, bytes, 0x108, Math.Min(file.Length, 0x38));
        WriteBigEndian(bytes, 0x140, info.TitleId);
        return bytes;
    }

    private static void WriteBigEndian(byte[] b, int offset, uint value)
    {
        b[offset] = (byte)(value >> 24);
        b[offset + 1] = (byte)(value >> 16);
        b[offset + 2] = (byte)(value >> 8);
        b[offset + 3] = (byte)value;
    }

    private static bool SafeName(string name) =>
        name.Length is > 0 and <= 0x38 && name is not ("." or "..") && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.All(c => c < 128);

    private static int ReadFully(Stream s, byte[] buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = s.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    // The pieces the player has already been told about, so a file that stays wrong on the server is not reported at every launch.
    private static HashSet<string> LoadReported(string dlcDir)
    {
        var path = Path.Combine(dlcDir, CheckedFile);
        try { return File.Exists(path) ? new HashSet<string>(File.ReadAllLines(path).Where(l => l.Length > 0), StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal); }
        catch (IOException) { return new HashSet<string>(StringComparer.Ordinal); }
    }

    private static void SaveReported(string dlcDir, HashSet<string> reported)
    {
        try { File.WriteAllLines(Path.Combine(dlcDir, CheckedFile), reported.OrderBy(x => x, StringComparer.Ordinal)); }
        catch (IOException) { /* the player is told again next time, which is harmless */ }
    }
}
