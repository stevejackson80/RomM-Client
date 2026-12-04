namespace RommFrontend.Core.Emulators;

/// <summary>How to get and start an emulator on Linux (the main definition describes the Windows build).</summary>
/// <param name="Source">Where the package comes from.</param>
/// <param name="ExeName">The file to start inside it.</param>
/// <param name="AppImage">Set when the package holds an AppImage: its file name (wildcards allowed). It is unpacked once at install time (an AppImage normally mounts itself through FUSE, which many systems lack, and a launcher process in between would also get in the way of closing the game).</param>
/// <param name="DataLinks">Where the emulator keeps its settings and data, redirected into the install (see <see cref="DataLink"/>); none for RetroArch, which has its own home folder.</param>
/// <param name="OldDataFolder">Where an earlier packaging kept the player's data, inside the install; it is moved up before installing.</param>
/// <param name="OldExeName">The program of that earlier packaging, inside <paramref name="OldDataFolder"/>; it still starts until the new one is in.</param>
public sealed record LinuxBuild(DownloadSource Source, string ExeName, string? AppImage = null, string ApproxSize = "", IReadOnlyList<DataLink>? DataLinks = null, string? OldDataFolder = null, string? OldExeName = null);
