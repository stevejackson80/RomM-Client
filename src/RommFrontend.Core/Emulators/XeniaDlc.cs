using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Downloadable content for Xbox 360 games in Xenia Canary. RomM keeps it in the game's dlc folder, usually as ZIP files each holding a
/// package (an STFS file named by its content ID, in folders such as 4D5307D1/00000002). Xenia has no way to be told about a package
/// from outside, so this does what its "Install Content" menu does, into <c>content/0000000000000000/&lt;title&gt;/00000002/&lt;package name&gt;</c>:
/// for a current build (see <see cref="XeniaBuild"/>) that is the package file itself; for an older one, and for title updates, it is
/// a folder of the unpacked files with a small header file beside it (<c>Headers/00000002/&lt;package name&gt;.header</c>).
/// A package is checked first (see <see cref="StfsPackage.Verify"/>), must be
/// downloadable content or a title update (content type 000B0000, which Xenia keeps the same way and some games, such as Pinball FX2, will not
/// open their later tables without), and must be for this game; one that is not is left out, and the player is told once. Of several title
/// updates only the newest is kept: Xenia applies just the first one it finds (<c>KernelState::ApplyTitleUpdate</c> takes
/// <c>title_updates.front()</c>, in Xenia Canary's <c>src/xenia/kernel/kernel_state.cc</c>), and each update patches the original game.
/// </summary>
public static class XeniaDlc
{
    /// <summary>The "marketplace content" content type, which is what downloadable content is.</summary>
    public const uint MarketplaceContent = 2;

    /// <summary>The "installed update" content type, which is what a title update is. It is kept like downloadable content, under its own type folder.</summary>
    public const uint TitleUpdateContent = 0x000B0000;

    private const string CheckedFile = ".xenia-dlc-reported";

    /// <summary>
    /// The folder in Xenia's content folder where title updates that were replaced are kept. It is inside, so that moving one there
    /// stays on one drive when the content folder is a link to another; Xenia only looks in the folders named for a user.
    /// </summary>
    public const string ReplacedFolder = "replaced-title-updates";

    private const string VersionsFile = ".xenia-update-versions";
    private const int HeaderFileLength = 0x14C;
    private const int LicenseOffset = 0x148;

    /// <summary>The hook <see cref="EmulatorDefinition.InstallDlc"/> runs for Xenia.</summary>
    public static Task<DlcInstallResult?> InstallAsync(LaunchContext ctx, string dlcDir, CancellationToken ct) =>
        Task.Run<DlcInstallResult?>(() => Install(Path.Combine(ctx.InstallDir, "content"), dlcDir, () => XeniaLicense.TitleIdOf(ctx.RomPath),
            XeniaBuild.ReadsPackageFiles(ctx.ExePath), ct), ct);

    /// <summary>
    /// Installs what is in <paramref name="dlcDir"/>. <paramref name="gameTitleId"/> is asked for only when there is content to
    /// install, or a title update to compare. With <paramref name="wholePackages"/> a pack is put in place as its package file
    /// (see <see cref="XeniaBuild"/>), otherwise unpacked with a header beside it. Title updates are unpacked either way.
    /// </summary>
    public static DlcInstallResult Install(string contentRoot, string dlcDir, Func<uint?> gameTitleId, bool wholePackages = false,
        CancellationToken ct = default)
    {
        List<DlcProblem> problems = new();
        List<XeniaUpdatePackage> updates = new();
        int installed = 0;
        int already = 0;
        if (!Directory.Exists(dlcDir)) return new DlcInstallResult(0, 0, problems);
        RemoveHalfInstalled(contentRoot);

        HashSet<string> reported = LoadReported(dlcDir);
        bool reportedNow = false;
        uint? title = null;
        bool titleKnown = false;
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

        foreach (string? path in Directory.EnumerateFiles(dlcDir, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            if (name.StartsWith('.')) continue;                       // this folder's own notes and half-done work
            string shown = Path.GetRelativePath(dlcDir, path).Replace('\\', '/');
            long size = new FileInfo(path).Length;
            bool isZip = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

            try
            {
                if (isZip)
                {
                    using (ZipArchive zip = ZipFile.OpenRead(path))
                    {
                        int packages = 0;
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name)) continue;   // a folder
                            using (Stream peek = entry.Open())
                            {
                                byte[] start = new byte[StfsPackage.StartLength];
                                if (ReadFully(peek, start) < start.Length || StfsPackage.ReadHeader(start) is null) continue;
                            }
                            packages++;
                            string inside = entry.FullName;
                            int index = zip.Entries.IndexOf(entry);
                            Handle(entry.Name, entry.Length, $"{shown}|{inside}|{size}", shown, () => entry.Open(), output => CopyEntry(path, index, output));
                        }
                        if (packages == 0) Report(shown, $"{shown}|{size}|none", "has no Xbox 360 content package in it");
                    }
                }
                else
                {
                    using (FileStream peek = File.OpenRead(path))
                    {
                        byte[] start = new byte[StfsPackage.StartLength];
                        if (ReadFully(peek, start) < start.Length || StfsPackage.ReadHeader(start) is null) continue;   // not content: ignored
                        Handle(name, size, $"{shown}|{size}", shown, () => File.OpenRead(path), output => CopyFile(path, output));
                    }
                }
            }
            catch (InvalidDataException) { Report(shown, $"{shown}|{size}|zip", "is not a ZIP file that can be read (it may be damaged)"); }
        }

        // What is being changed in Xenia, so that a failure there can be said about the right file. Not noted as reported: it is
        // worth saying again until it works.
        DlcProblem? atRisk = null;
        foreach (IGrouping<uint, XeniaUpdatePackage> game in updates.GroupBy(u => u.Info.TitleId))
        {
            atRisk = new DlcProblem(game.First().ShownName, "couldn't be installed. Close Xenia, check there's free space, then start the game again", Local: true);
            try { InstallNewestUpdate(game.Key, [.. game]); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problems.Add(atRisk); }
        }
        if (reportedNow) SaveReported(dlcDir, reported);
        return new DlcInstallResult(installed, already, problems);

        void Handle(string packageName, long packageSize, string key, string shownName, Func<Stream> open, Action<Stream> copy)
        {
            ct.ThrowIfCancellationRequested();
            if (reported.Contains(key)) return;
            if (!SafeName(packageName)) { Report(shownName, key, $"has a package with a name that can't be used ({packageName})"); return; }

            // The first bytes say where it belongs, and whether it was installed before (then nothing more is read).
            byte[] head = new byte[StfsPackage.StartLength];
            using (Stream s = open())
            {
                if (ReadFully(s, head) < head.Length)
                {
                    Report(shownName, key, "ends before its header is complete");
                    return;
                }
            }
            StfsHeaderInfo info = StfsPackage.ReadHeader(head)!;
            if (info.ContentType == XeniaLicense.ArcadeContent) return;   // the game itself, kept in this folder: it is launched, not installed
            (string Folder, string Header) target = Target(contentRoot, info.TitleId, packageName, info.ContentType);
            bool asFile = wholePackages && info.ContentType == MarketplaceContent;
            if (asFile && File.Exists(target.Folder))   // the package itself, where an unpacked one would have its folder
            {
                already++;
                return;
            }
            // A title update that is there may be an older one under the same name, so those are compared further down.
            if (!asFile && info.ContentType != TitleUpdateContent && Directory.Exists(target.Folder) && File.Exists(target.Header))
            {
                // Not noted as reported: it is worth saying again until it works.
                if (!AddMissingLicense(target.Header, info, packageName))
                {
                    string reason = $"couldn't be unlocked. Close Xenia, check {Path.GetFileName(target.Header)} isn't read-only, then start the game again";
                    if (!problems.Any(p => p.Reason == reason)) problems.Add(new DlcProblem(shownName, reason, Local: true));   // a pack kept twice
                }
                already++;
                return;
            }

            if (info.ContentType is not (MarketplaceContent or TitleUpdateContent))
            {
                Report(shownName, key, $"is not downloadable content or a title update (it is content type {info.ContentType:X8}; only those are installed)");
                return;
            }
            if (GameTitle() is { } game && game != info.TitleId)
            {
                Report(shownName, key, $"is for another game: it belongs to {Describe(info)} ({info.TitleId:X8}), and this game is {game:X8}");
                return;
            }

            if (info.ContentType == TitleUpdateContent)
            {
                updates.Add(new XeniaUpdatePackage(packageName, key, shownName, info, copy));
                return;
            }
            try
            {
                if (Unpack(packageName, key, shownName, info, copy, (package, file) =>
                    {
                        if (asFile) PlaceFile(file, info, packageName);
                        else Place(package, packageName);
                    })) installed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add(new DlcProblem(shownName, "couldn't be installed. Close Xenia, check there's free space, then start the game again", Local: true));
            }
        }

        // Copies a checked package to where Xenia keeps it, replacing an unpacked one and its header. It is copied outside the
        // folders Xenia lists and moved in, so that a run that is cut off leaves no half a package there.
        void PlaceFile(Stream package, StfsHeaderInfo info, string packageName)
        {
            (string Folder, string Header) target = Target(contentRoot, info.TitleId, packageName, info.ContentType);
            Directory.CreateDirectory(contentRoot);
            string staging = Path.Combine(contentRoot, ".installing-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (FileStream output = File.Create(staging))
                {
                    package.Position = 0;
                    package.CopyTo(output);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target.Folder)!);
                if (Directory.Exists(target.Folder)) Directory.Delete(target.Folder, true);
                if (File.Exists(target.Header)) File.Delete(target.Header);
                File.Move(staging, target.Folder);
            }
            finally { if (File.Exists(staging)) File.Delete(staging); }
        }

        // Checks a package and hands it to use. False (and the player is told) if it is not sound.
        bool Unpack(string packageName, string key, string shownName, StfsHeaderInfo expected, Action<Stream> copy, Action<StfsPackage, Stream> use)
        {
            // Copy it to a file first: it is read in many places, and a ZIP's stream cannot be.
            string temp = Path.Combine(dlcDir, ".extracting-" + Guid.NewGuid().ToString("N"));
            try
            {
                try
                {
                    using (FileStream output = File.Create(temp))
                    {
                        copy(output);
                    }
                }
                catch (InvalidDataException)
                {
                    Report(shownName, key, "can't be unpacked (it may be damaged)");
                    return false;
                }
                using (FileStream file = File.OpenRead(temp))
                {
                    StfsPackage? package = StfsPackage.Open(file, out string? openProblem);
                    if (package is null) { Report(shownName, key, openProblem ?? "is not an Xbox 360 package"); return false; }
                    // Where it goes was decided from the header read first, so the two must agree.
                    if (package.Info.TitleId != expected.TitleId || package.Info.ContentType != expected.ContentType)
                    {
                        Report(shownName, key, "changed while it was being installed");
                        return false;
                    }
                    IReadOnlyList<string> found = package.Verify(ct);
                    if (found.Count > 0) { Report(shownName, key, found[0]); return false; }

                    try
                    {
                        use(package, file);
                        return true;
                    }
                    catch (InvalidDataException ex)
                    {
                        Report(shownName, key, "can't be unpacked: " + ex.Message.TrimEnd('.').ToLowerInvariant());
                        return false;
                    }
                }
            }
            finally { try { File.Delete(temp); } catch (IOException) { } }
        }

        // Unpacks a checked package to where Xenia keeps it and writes its header. It is unpacked outside the folders Xenia lists, so
        // that a run that is cut off leaves nothing there for it to apply.
        void Place(StfsPackage package, string packageName)
        {
            (string Folder, string Header) target = Target(contentRoot, package.Info.TitleId, packageName, package.Info.ContentType);
            string staging = Path.Combine(contentRoot, ".installing-" + Guid.NewGuid().ToString("N"));
            try
            {
                package.ExtractTo(staging, ct);
                Directory.CreateDirectory(Path.GetDirectoryName(target.Folder)!);
                string? aside = null;
                if (File.Exists(target.Folder)) File.Delete(target.Folder);   // a package file, from a newer Xenia
                if (Directory.Exists(target.Folder))
                {
                    if (package.Info.ContentType == TitleUpdateContent) aside = SetAside(contentRoot, package.Info.TitleId, packageName);
                    else Directory.Delete(target.Folder, true);
                }
                try
                {
                    Directory.Move(staging, target.Folder);
                    Directory.CreateDirectory(Path.GetDirectoryName(target.Header)!);
                    File.WriteAllBytes(target.Header, HeaderFile(package.Info, packageName));
                }
                catch when (aside is not null)
                {
                    PutBack(aside, target);    // better the older update than none
                    throw;
                }
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
        }

        // Which update is newest is only said by the patch inside it, so each is read once to find out, and the answer is noted.
        void InstallNewestUpdate(uint titleId, List<XeniaUpdatePackage> found)
        {
            Dictionary<string, uint?> versions = LoadVersions(dlcDir);
            List<(XeniaUpdatePackage Update, uint Version)> known = new();
            List<XeniaUpdatePackage> unknown = new();
            foreach (XeniaUpdatePackage update in found)
            {
                string noted = $"{update.Key}|{File.GetLastWriteTimeUtc(Path.Combine(dlcDir, update.ShownName)).Ticks}";
                if (!versions.TryGetValue(noted, out uint? version))
                {
                    uint? read = null;
                    if (!Unpack(update.Name, update.Key, update.ShownName, update.Info, update.Copy, (package, _) => read = XexPatchVersion.Read(package))) continue;
                    version = versions[noted] = read;    // "doesn't say" is noted too, so it isn't unpacked at every start
                }
                if (version is { } said) known.Add((update, said));
                else unknown.Add(update);
            }
            SaveVersions(dlcDir, versions);

            // Said once, and noted apart from the file itself: it must stay a candidate, for when nothing else says its version.
            void LeftOut()
            {
                foreach (XeniaUpdatePackage other in unknown.Where(u => !Directory.Exists(Target(contentRoot, titleId, u.Name, TitleUpdateContent).Folder)))
                    Report(other.ShownName, other.Key + "|unversioned", "doesn't say which version of the game it updates to, so it was left out");
            }

            // Xenia has one that does say: another beside it could be the one it applies.
            if (known.Count == 0 && InstalledUpdates(contentRoot, titleId).Count > 0)
            {
                LeftOut();
                return;
            }

            // When none of them says its version there is nothing to compare, so each name is installed once and nothing is removed.
            if (known.Count == 0)
            {
                foreach (XeniaUpdatePackage update in unknown)
                {
                    (string Folder, string Header) there = Target(contentRoot, titleId, update.Name, TitleUpdateContent);
                    if (Directory.Exists(there.Folder) && File.Exists(there.Header)) already++;
                    else if (Unpack(update.Name, update.Key, update.ShownName, update.Info, update.Copy, (package, _) => Place(package, update.Name))) installed++;
                }
                return;
            }

            foreach ((XeniaUpdatePackage update, uint version) in known.OrderByDescending(k => k.Version))
            {
                atRisk = new DlcProblem(update.ShownName, "couldn't be installed. Close Xenia, check there's free space, then start the game again", Local: true);
                (string Name, uint Version) have = InstalledUpdates(contentRoot, titleId).OrderByDescending(u => u.Version).FirstOrDefault();
                if (have.Name is not null && have.Version >= version) already++;
                else
                {
                    if (!Unpack(update.Name, update.Key, update.ShownName, update.Info, update.Copy,
                            (package, _) => Place(package, update.Name))) continue;   // the next newest, then
                    have = (update.Name, version);
                    installed++;
                }

                // Older ones, however they got there, would be applied instead if Xenia found them first.
                foreach ((string name, uint older) in InstalledUpdates(contentRoot, titleId))
                {
                    if (older < have.Version && !string.Equals(name, have.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        atRisk = new DlcProblem(name, "is an older update that couldn't be removed from Xenia. Close Xenia, then start the game again", Local: true);
                        SetAside(contentRoot, titleId, name);
                    }
                }

                LeftOut();    // only now that another update is in place
                return;
            }
        }
    }

    // The title updates Xenia would find for a game and whose version can be read. Xenia skips a folder without its header file
    // (ContentManager::ListContent drops a package that is not valid, and a folder's is read from that file), so those are not
    // listed. Nor is one that does not say its version, which is therefore never removed.
    private static List<(string Name, uint Version)> InstalledUpdates(string contentRoot, uint titleId)
    {
        List<(string Name, uint Version)> updates = new();
        string root = Path.GetDirectoryName(Target(contentRoot, titleId, "any", TitleUpdateContent).Folder)!;
        if (!Directory.Exists(root)) return updates;
        foreach (string folder in Directory.GetDirectories(root))
        {
            string name = Path.GetFileName(folder);
            if (File.Exists(Target(contentRoot, titleId, name, TitleUpdateContent).Header) && XexPatchVersion.ReadFolder(folder) is { } version)
                updates.Add((name, version));
        }
        return updates;
    }

    // What a run that was cut off while unpacking or copying left behind.
    private static void RemoveHalfInstalled(string contentRoot)
    {
        if (!Directory.Exists(contentRoot)) return;
        foreach (string file in Directory.GetFiles(contentRoot, ".installing-*"))
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* tried again next time */ }
        }
        foreach (string folder in Directory.GetDirectories(contentRoot, ".installing-*"))
        {
            try { Directory.Delete(folder, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* tried again next time */ }
        }
    }

    // Takes an update out of Xenia without losing it, and says where it went: it may be one the player needs back (a patch is for one
    // release of a game, and a higher version for another release would not apply). The folder goes first, so that if it is in use
    // nothing has changed.
    private static string SetAside(string contentRoot, uint titleId, string name)
    {
        (string Folder, string Header) there = Target(contentRoot, titleId, name, TitleUpdateContent);
        string aside = Path.Combine(contentRoot, ReplacedFolder, titleId.ToString("X8"), name);
        Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
        // Updates often share a name, so an earlier copy kept under this one is not written over.
        string first = aside;
        for (int copy = 2; Directory.Exists(aside) || File.Exists(aside + ".header"); copy++) aside = $"{first}_{copy}";
        Directory.Move(there.Folder, aside);
        if (File.Exists(there.Header)) File.Move(there.Header, aside + ".header", true);
        return aside;
    }

    // Undoes SetAside after what was to replace it could not be put there. A failure here is left for the first one to report.
    private static void PutBack(string aside, (string Folder, string Header) there)
    {
        try
        {
            if (Directory.Exists(there.Folder)) Directory.Delete(there.Folder, true);
            Directory.Move(aside, there.Folder);
            if (File.Exists(aside + ".header"))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(there.Header)!);
                File.Move(aside + ".header", there.Header, true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* it is still in the replaced folder */ }
    }

    // These reopen the file, because an update is unpacked after every download has been looked at. A ZIP's entry is found again by
    // its place in the list, not its name: two can have one name, and the one copied must be the one that was checked.
    private static void CopyEntry(string zipPath, int index, Stream output)
    {
        using (ZipArchive zip = ZipFile.OpenRead(zipPath))
        {
            using (Stream input = zip.Entries[index].Open())
            {
                input.CopyTo(output);
            }
        }
    }

    private static void CopyFile(string path, Stream output)
    {
        using (FileStream input = File.OpenRead(path))
        {
            input.CopyTo(output);
        }
    }

    private static string Describe(StfsHeaderInfo info) => info.TitleName.Length > 0 ? info.TitleName : "another game";

    /// <summary>Where Xenia keeps an installed package and its header file. Downloadable content and title updates are shared by every profile, so they are under user 0.</summary>
    public static (string Folder, string Header) Target(string contentRoot, uint titleId, string packageName, uint contentType = MarketplaceContent)
    {
        string title = Path.Combine(contentRoot, "0000000000000000", titleId.ToString("X8"));
        return (Path.Combine(title, contentType.ToString("X8"), packageName),
                Path.Combine(title, "Headers", contentType.ToString("X8"), packageName + ".header"));
    }

    /// <summary>
    /// The header file Xenia writes beside an installed package (332 bytes, as written by its Install Content): a 1, the content type, the
    /// display name in UTF-16 (big-endian) from byte 8, the package's file name in ASCII from byte 0x108, and the title ID at 0x140.
    /// The package's licence is at 0x148, little-endian unlike the rest: Xenia build 02d2cb5cc reads it as the computer stores
    /// numbers, and a game treats a pack with none as not owned, whatever the license_mask setting of 1 says
    /// (LoadPackageLicenseMask).
    /// </summary>
    public static byte[] HeaderFile(StfsHeaderInfo info, string packageName)
    {
        byte[] bytes = new byte[HeaderFileLength];
        WriteBigEndian(bytes, 0, 1);
        WriteBigEndian(bytes, 4, info.ContentType);
        byte[] name = Encoding.BigEndianUnicode.GetBytes(info.DisplayName);
        Array.Copy(name, 0, bytes, 8, Math.Min(name.Length, 0x80));
        byte[] file = Encoding.ASCII.GetBytes(packageName);
        Array.Copy(file, 0, bytes, 0x108, Math.Min(file.Length, 0x38));
        WriteBigEndian(bytes, 0x140, info.TitleId);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(LicenseOffset), info.LicenseMask);
        return bytes;
    }

    // Versions up to 1.0.2-rc.1.1 left the licence empty. Only a header that is exactly what they wrote is replaced; any other, or
    // one that can't be read, is left alone. The licence is taken from the package's start without checking the whole file, which
    // would mean reading every installed pack again at each start. False when a licence is missing and can't be written.
    private static bool AddMissingLicense(string header, StfsHeaderInfo info, string packageName)
    {
        if (info.LicenseMask == 0) return true;
        byte[] unlicensed = HeaderFile(info with { LicenseMask = 0 }, packageName);
        try
        {
            if (new FileInfo(header).Length != unlicensed.Length || !File.ReadAllBytes(header).AsSpan().SequenceEqual(unlicensed)) return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }   // looked at again next start
        // Written beside it and swapped in, so a write that is cut off can't leave a short header, which would never be repaired.
        string beside = header + ".new";
        try
        {
            if ((File.GetAttributes(header) & FileAttributes.ReadOnly) != 0) return false;   // a rename would replace it on Linux
            File.WriteAllBytes(beside, HeaderFile(info, packageName));
            File.Move(beside, header, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(beside); } catch (Exception inner) when (inner is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    private static void WriteBigEndian(byte[] b, int offset, uint value)
    {
        b[offset] = (byte)(value >> 24);
        b[offset + 1] = (byte)(value >> 16);
        b[offset + 2] = (byte)(value >> 8);
        b[offset + 3] = (byte)value;
    }

    private static bool SafeName(string name) =>
        name.Length is > 0 and <= 0x38 && name[^1] is not ('.' or ' ') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.All(c => c < 128);

    private static int ReadFully(Stream s, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = s.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    // One line for each title update looked at: the version its patch brings the game to, then what identifies the copy.
    private static Dictionary<string, uint?> LoadVersions(string dlcDir)
    {
        Dictionary<string, uint?> versions = new(StringComparer.Ordinal);
        string path = Path.Combine(dlcDir, VersionsFile);
        try
        {
            if (!File.Exists(path)) return versions;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] parts = line.Split('|', 2);
                if (parts.Length != 2) continue;
                if (parts[0] == "-") versions[parts[1]] = null;
                else if (uint.TryParse(parts[0], out uint version)) versions[parts[1]] = version;
            }
        }
        catch (IOException) { /* they are looked at again */ }
        return versions;
    }

    private static void SaveVersions(string dlcDir, Dictionary<string, uint?> versions)
    {
        try { File.WriteAllLines(Path.Combine(dlcDir, VersionsFile), versions.Select(v => $"{v.Value?.ToString() ?? "-"}|{v.Key}").OrderBy(x => x, StringComparer.Ordinal)); }
        catch (IOException) { /* they are looked at again next time, which is harmless */ }
    }

    // The pieces the player has already been told about, so a file that stays wrong on the server is not reported at every launch.
    private static HashSet<string> LoadReported(string dlcDir)
    {
        string path = Path.Combine(dlcDir, CheckedFile);
        try { return File.Exists(path) ? new HashSet<string>(File.ReadAllLines(path).Where(l => l.Length > 0), StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal); }
        catch (IOException) { return new HashSet<string>(StringComparer.Ordinal); }
    }

    private static void SaveReported(string dlcDir, HashSet<string> reported)
    {
        try { File.WriteAllLines(Path.Combine(dlcDir, CheckedFile), reported.OrderBy(x => x, StringComparer.Ordinal)); }
        catch (IOException) { /* the player is told again next time, which is harmless */ }
    }
}
