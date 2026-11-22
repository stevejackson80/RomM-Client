namespace RommFrontend.Core.Emulators;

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
