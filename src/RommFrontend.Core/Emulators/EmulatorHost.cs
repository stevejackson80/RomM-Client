namespace RommFrontend.Core.Emulators;

/// <summary>Which system emulators are being set up for: the downloads, file names and options differ between Windows and Linux.</summary>
public sealed record EmulatorHost(bool IsLinux)
{
    public static EmulatorHost Windows { get; } = new(false);
    public static EmulatorHost Linux { get; } = new(true);

    /// <summary>The system this program is running on.</summary>
    public static EmulatorHost Current { get; } = new(OperatingSystem.IsLinux());

    /// <summary>The extension of a native library: libretro cores are .dll files on Windows and .so files on Linux.</summary>
    public string LibraryExtension => IsLinux ? "so" : "dll";

    /// <summary>The platform folder on libretro's build server.</summary>
    public string BuildbotFolder => IsLinux ? "linux" : "windows";

    public string Name => IsLinux ? "Linux" : "Windows";
}

/// <summary>Which of the user-level XDG folders a Linux emulator keeps something in.</summary>
public enum XdgBase { Config, Data }

/// <summary>
/// One of an emulator's own Linux folders (for example "~/.config/PCSX2"), pointed at a folder inside its install so the
/// emulator keeps everything there and nothing lands in the player's real home. <paramref name="Name"/> is the path below the
/// XDG folder; <paramref name="Target"/> is relative to the install folder ("" = the install folder itself).
/// </summary>
public sealed record DataLink(XdgBase Base, string Name, string Target = "");

/// <summary>How to get and start an emulator on Linux (the main definition describes the Windows build).</summary>
/// <param name="Source">Where the package comes from.</param>
/// <param name="ExeName">The file to start inside it.</param>
/// <param name="AppImage">Set when the package holds an AppImage: its file name (wildcards allowed). It is unpacked once at install time (an AppImage normally mounts itself through FUSE, which many systems lack, and a launcher process in between would also get in the way of closing the game).</param>
/// <param name="DataLinks">Where the emulator keeps its settings and data, redirected into the install (see <see cref="DataLink"/>); none for RetroArch, which has its own home folder.</param>
public sealed record LinuxBuild(DownloadSource Source, string ExeName, string? AppImage = null, string ApproxSize = "", IReadOnlyList<DataLink>? DataLinks = null);
