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
