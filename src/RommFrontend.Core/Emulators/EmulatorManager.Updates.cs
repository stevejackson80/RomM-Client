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

/// <summary>What looking for updates found: the ones that are newer, how many things were looked at, and how many could not be reached.</summary>
public sealed record UpdateCheckResult(IReadOnlyList<EmulatorUpdate> Updates, int Checked, int Failed);

/// <summary>How updating one emulator went: <see cref="Error"/> is null when it worked.</summary>
public sealed record UpdateOutcome(EmulatorUpdate Update, Exception? Error);

/// <summary>
/// Looking for newer builds of the emulators that are installed (and RetroArch's cores), and updating them in place. Nothing records which
/// version is installed: what is kept is when each was installed, and an update exists when the latest build came out after that. An
/// emulator installed before this was kept is dated by when its folder was made.
/// </summary>
public sealed partial class EmulatorManager
{
    private static readonly object RecordsLock = new();

    private string RecordsFile => Path.Combine(paths.Emulators, "installed.txt");

    internal static string CoreKey(EmulatorDefinition e, string core) => e.Id + "/" + core;

    private Dictionary<string, DateTimeOffset> ReadRecords()
    {
        Dictionary<string, DateTimeOffset> map = new(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(RecordsFile)) return map;
            foreach (string line in File.ReadAllLines(RecordsFile))
            {
                int tab = line.IndexOf('\t');
                if (tab > 0 && DateTimeOffset.TryParse(line[(tab + 1)..], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset when))
                    map[line[..tab]] = when;
            }
        }
        catch (IOException) { }
        return map;
    }

    /// <summary>Notes that this emulator (or core) was installed or updated just now.</summary>
    internal void RecordInstalled(string key, DateTimeOffset? at = null)
    {
        lock (RecordsLock)
        {
            try
            {
                Dictionary<string, DateTimeOffset> map = ReadRecords();
                map[key] = at ?? DateTimeOffset.UtcNow;
                Directory.CreateDirectory(paths.Emulators);
                File.WriteAllLines(RecordsFile, map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "\t" + p.Value.ToString("o", CultureInfo.InvariantCulture)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The record that RetroArch moved to libretro's stable builds: the time of the first stable install or update.</summary>
    private const string StableKey = "retroarch#stable";

    /// <summary>Notes that RetroArch is on the stable builds from now on (the first call is what counts). Call it before recording what was installed.</summary>
    private void MarkStable(EmulatorDefinition e)
    {
        if (!e.IsRetroArch) return;
        lock (RecordsLock) { if (ReadRecords().ContainsKey(StableKey)) return; }
        RecordInstalled(StableKey);
    }

    /// <summary>
    /// When the installed emulator or core was put there: what was recorded, else when its folder or file was made. RetroArch or a core put
    /// there before the stable builds were used (it came from the nightly build) counts as never installed, so it is offered once to move over.
    /// </summary>
    private DateTimeOffset InstalledAt(EmulatorDefinition e, string? core)
    {
        string key = core is null ? e.Id : CoreKey(e, core);
        lock (RecordsLock)
        {
            Dictionary<string, DateTimeOffset> records = ReadRecords();
            records.TryGetValue(key, out DateTimeOffset recorded);
            if (e.IsRetroArch && (!records.TryGetValue(StableKey, out DateTimeOffset stableSince) || !records.ContainsKey(key) || recorded < stableSince)) return DateTimeOffset.MinValue;
            if (records.ContainsKey(key)) return recorded;
        }
        return core is null
            ? new DateTimeOffset(Directory.GetCreationTimeUtc(InstallDir(e)), TimeSpan.Zero)
            : new DateTimeOffset(File.GetCreationTimeUtc(CorePath(e, core)!), TimeSpan.Zero);
    }

    /// <summary>
    /// A platform whose default core changed (to match RomM's web player) keeps the core it had, for a player who already has that core
    /// installed and never chose one: otherwise their next game there would start without its saves and resume point (they would still be
    /// there, under the old core). Done once per account; returns true when a choice was stored.
    /// </summary>
    public bool KeepFormerDefaults(IEnumerable<string> platformSlugs)
    {
        if (settings.FormerCoreDefaultsKept) return false;
        EmulatorDefinition retroarch = EmulatorCatalog.RetroArch;
        bool changed = false;
        foreach (string? slug in platformSlugs.Distinct())
        {
            if (!PlatformCatalog.FormerDefaults.TryGetValue(PlatformCatalog.Canonical(slug), out string? former)) continue;
            if (settings.EmulatorForPlatform(slug) is not null) continue;
            if (!IsInstalled(retroarch, former)) continue;
            settings.SetEmulatorForPlatform(slug, new EmulatorChoice(retroarch.Id, former).Key);
            changed = true;
        }
        settings.FormerCoreDefaultsKept = true;
        return changed;
    }

    private string VersionsFile => Path.Combine(paths.Emulators, "installed-versions.txt");

    private Dictionary<string, string> ReadVersions()
    {
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(VersionsFile)) return map;
            foreach (string line in File.ReadAllLines(VersionsFile))
            {
                int tab = line.IndexOf('\t');
                if (tab > 0 && tab < line.Length - 1) map[line[..tab]] = line[(tab + 1)..];
            }
        }
        catch (IOException) { }
        return map;
    }

    private void WriteVersions(Dictionary<string, string> map)
    {
        Directory.CreateDirectory(paths.Emulators);
        File.WriteAllLines(VersionsFile, map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "\t" + p.Value));
    }

    /// <summary>Notes the version that was installed or updated to ("v1.22.2", "2609b"); nothing is noted for a build that has no name.</summary>
    internal void RecordVersion(string key, string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return;
        lock (RecordsLock)
        {
            try
            {
                Dictionary<string, string> map = ReadVersions();
                map[key] = label.Trim();
                WriteVersions(map);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The version of the installed emulator or core, when it is known: recorded when it was installed or updated, or worked out when a check found nothing newer.</summary>
    public string? InstalledVersion(EmulatorDefinition e, string? core = null)
    {
        lock (RecordsLock) return ReadVersions().TryGetValue(core is null ? e.Id : CoreKey(e, core), out string? v) ? v : null;
    }

    /// <summary>
    /// The platforms RetroArch is playing now (its default for them, or the core the player chose), by their canonical name: the ones the
    /// RetroArch-wide Controls choice applies to. A platform another emulator plays (PlayStation with DuckStation, say) is left out.
    /// </summary>
    public IReadOnlyList<string> RetroArchPlatforms() =>
        PlatformCatalog.RetroArchCoreOptions.Keys
            .Where(key => EmulatorCatalog.Resolve(key, null, settings.EmulatorForPlatform(key), Host) is { Emulator.IsRetroArch: true })
            .ToList();

    /// <summary>How many of the RetroArch platforms are set to Custom controls, and how many there are.</summary>
    public (int Custom, int Total) RetroArchControlsCount()
    {
        IReadOnlyList<string> all = RetroArchPlatforms();
        return (all.Count(p => settings.ControllerModeFor(p) == Controllers.ControllerMode.Custom), all.Count);
    }

    /// <summary>
    /// Sets every platform RetroArch plays to the emulator's own controls or to Custom, in one go. Nothing about the controls themselves
    /// changes: what was remapped for a platform is kept for when it is Custom again.
    /// </summary>
    public void SetRetroArchControls(Controllers.ControllerMode mode)
    {
        foreach (string platform in RetroArchPlatforms()) settings.SetControllerMode(platform, mode);
        settingsChanged?.Invoke();
    }

    /// <summary>Whether this emulator (and for RetroArch this core, when one is given) is on this computer.</summary>
    public bool IsInstalled(EmulatorDefinition e, string? core = null) =>
        FindExe(e) is not null && (core is null || File.Exists(CorePath(e, core)));

    /// <summary>When the installed emulator or core was installed or last updated, or null if it is not installed.</summary>
    public DateTimeOffset? InstalledSince(EmulatorDefinition e, string? core = null)
    {
        if (!IsInstalled(e, core)) return null;
        string key = core is null ? e.Id : CoreKey(e, core);
        lock (RecordsLock) { if (ReadRecords().TryGetValue(key, out DateTimeOffset recorded)) return recorded; }
        return core is null ? new DateTimeOffset(Directory.GetCreationTimeUtc(InstallDir(e)), TimeSpan.Zero)
            : new DateTimeOffset(File.GetCreationTimeUtc(CorePath(e, core)!), TimeSpan.Zero);
    }

    /// <summary>
    /// Takes an emulator (its whole folder, with the settings the app wrote there) or one RetroArch core off this computer. Saves and
    /// resume points are kept elsewhere and are not touched, so installing it again brings them back.
    /// </summary>
    public void Uninstall(EmulatorDefinition e, string? core = null)
    {
        if (core is not null)
        {
            string file = CorePath(e, core)!;
            if (File.Exists(file)) File.Delete(file);
            ForgetRecords(k => k == CoreKey(e, core));
            return;
        }
        string dir = InstallDir(e);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        ForgetRecords(k => k == e.Id || k.StartsWith(e.Id + "/", StringComparison.Ordinal) || (e.IsRetroArch && k == StableKey));
    }

    private void ForgetRecords(Func<string, bool> match)
    {
        lock (RecordsLock)
        {
            try
            {
                Dictionary<string, string> versions = ReadVersions();
                if (versions.Keys.Where(match).ToList() is { Count: > 0 } oldVersions)
                {
                    foreach (string? k in oldVersions) versions.Remove(k);
                    WriteVersions(versions);
                }
                Dictionary<string, DateTimeOffset> map = ReadRecords();
                if (map.Keys.Where(match).ToList() is not { Count: > 0 } gone) return;
                foreach (string? k in gone) map.Remove(k);
                File.WriteAllLines(RecordsFile, map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "\t" + p.Value.ToString("o", CultureInfo.InvariantCulture)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
    /// <summary>The installed RetroArch cores: "gambatte_libretro" and so on.</summary>
    private IEnumerable<string> InstalledCores(EmulatorDefinition e)
    {
        string dir = Path.Combine(InstallDir(e), "cores");
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*_libretro." + Host.LibraryExtension).Select(f => Path.GetFileNameWithoutExtension(f)).OrderBy(c => c, StringComparer.Ordinal)
            : [];
    }

    /// <summary>Every emulator that is installed, with every RetroArch core that is.</summary>
    public IReadOnlyList<(EmulatorDefinition Emulator, string? Core)> InstalledTargets()
    {
        List<(EmulatorDefinition, string?)> targets = new();
        foreach (EmulatorDefinition? e in EmulatorCatalog.All.Where(x => x.IsAvailableOn(Host)))
        {
            if (FindExe(e) is null) continue;
            targets.Add((e, null));
            if (e.IsRetroArch) targets.AddRange(InstalledCores(e).Select(c => (e, (string?)c)));
        }
        return targets;
    }

    /// <summary>What plays a platform: its emulator and, for RetroArch, its core, whichever of them are installed.</summary>
    public IReadOnlyList<(EmulatorDefinition Emulator, string? Core)> TargetsFor(EmulatorRequirement req)
    {
        List<(EmulatorDefinition, string?)> targets = new();
        if (FindExe(req.Emulator) is null) return targets;
        targets.Add((req.Emulator, null));
        if (req.Core is { } core && File.Exists(CorePath(req.Emulator, core))) targets.Add((req.Emulator, core));
        return targets;
    }

    /// <summary>Looks for newer builds of everything installed.</summary>
    public Task<UpdateCheckResult> CheckAllAsync(CancellationToken ct) => CheckAsync(InstalledTargets(), ct);

    /// <summary>Looks for a newer build of what plays one platform (its emulator, and its core for RetroArch).</summary>
    public Task<UpdateCheckResult> CheckAsync(EmulatorRequirement req, CancellationToken ct) => CheckAsync(TargetsFor(req), ct);

    public async Task<UpdateCheckResult> CheckAsync(IReadOnlyList<(EmulatorDefinition Emulator, string? Core)> targets, CancellationToken ct)
    {
        // A few at a time: GitHub and the build servers are polite to a few questions, not a flood.
        using (SemaphoreSlim gate = new(4))
        {
            List<EmulatorUpdate> found = new();
            int failed = 0;
            await Task.WhenAll(targets.Select(async target =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    (EmulatorDefinition? e, string? core) = target;
                    DownloadSource source = core is null ? e.SourceFor(Host) : new LibretroStable(Host.BuildbotFolder, "RetroArch_cores.7z");
                    LatestBuild build = await source.ResolveBuildAsync(Http, ct);
                    DateTimeOffset installed = InstalledAt(e, core);
                    string key = core is null ? e.Id : CoreKey(e, core);
                    if (build.Published is { } published && published > installed)
                        lock (found) found.Add(new EmulatorUpdate(key, e, core, build, installed, InstalledVersion(e, core)));
                    else if (build.Label is { Length: > 0 } label && InstalledVersion(e, core) is null && IsInstalled(e, core))
                        RecordVersion(key, label);   // nothing newer than what is installed, so what is installed is this one
                }
                catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    Interlocked.Increment(ref failed);   // offline, rate limited, or the page changed: not an update, and not worth stopping for
                }
                finally { gate.Release(); }
            }));
            ct.ThrowIfCancellationRequested();
            return new UpdateCheckResult(found.OrderBy(u => u.Emulator.Name, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.Core, StringComparer.Ordinal).ToList(), targets.Count, failed);
        }
    }

    /// <summary>
    /// Installs the newer build over the one installed, the way a first install does: downloaded and unpacked into the same folder. Files
    /// that are the emulator's or the player's settings (and everything else the package does not contain: saves, games, BIOS) are kept.
    /// </summary>
    public async Task UpdateAsync(EmulatorUpdate update, IProgress<(string stage, double fraction)>? progress, CancellationToken ct, IReadOnlyCollection<string>? withCores = null)
    {
        EmulatorDefinition e = update.Emulator;
        string dir = InstallDir(e);
        LatestBuild build = update.Build;
        if (update.Core is { } core)
        {
            // RetroArch's cores come out of one archive: when several are updated together they are all unpacked in the one pass, so the
            // others find themselves done already.
            if (InstalledAt(e, core) >= (build.Published ?? DateTimeOffset.MaxValue)) return;
            await InstallCoresAsync(e, [.. (withCores ?? []).Append(core).Distinct()], progress, ct);
            return;
        }
        else
        {
            await DownloadAndExtractAsync(build.Url, build.FileName, dir, $"Downloading {e.Name}", progress, ct, update: true);
            if (Host.IsLinux && e.Linux?.AppImage is { } image)
                await UnpackAppImageAsync(dir, image, progress, ct, merge: true);
            if (FindExe(e) is not { } exe)
                throw new InvalidOperationException($"{e.Name} was updated but {e.ExeNameFor(Host)} was not found in the package.");
            MakeExecutable(exe);
        }
        MarkStable(e);
        RecordInstalled(update.Key);
        RecordVersion(update.Key, build.Label);
    }

    /// <summary>
    /// Updates several at once. Two things of the same emulator (RetroArch and its cores) go one after the other, since they share a folder;
    /// everything else downloads side by side. One failing does not stop the others: each outcome says how it went.
    /// </summary>
    public async Task<IReadOnlyList<UpdateOutcome>> UpdateAllAsync(IEnumerable<EmulatorUpdate> updates, Action<EmulatorUpdate, (string stage, double fraction)>? report, CancellationToken ct)
    {
        List<EmulatorUpdate> list = updates.ToList();
        Dictionary<string, SemaphoreSlim> locks = list.Select(u => u.Emulator.Id).Distinct().ToDictionary(id => id, _ => new SemaphoreSlim(1));
        try
        {
            // Stopping (the token) ends each outcome as cancelled rather than throwing, so what had finished is still reported.
            return await Task.WhenAll(list.Select(async u =>
            {
                SemaphoreSlim gate = locks[u.Emulator.Id];
                bool entered = false;
                try
                {
                    await gate.WaitAsync(ct);
                    entered = true;
                    List<string> sameCores = list.Where(x => x.Emulator.Id == u.Emulator.Id && x.Core is not null).Select(x => x.Core!).ToList();
                    await UpdateAsync(u, new Progress<(string, double)>(p => report?.Invoke(u, p)), ct, sameCores);
                    return new UpdateOutcome(u, null);
                }
                catch (Exception ex)
                {
                    return new UpdateOutcome(u, ex);
                }
                finally { if (entered) gate.Release(); }
            }));
        }
        finally { foreach (SemaphoreSlim l in locks.Values) l.Dispose(); }
    }
}
