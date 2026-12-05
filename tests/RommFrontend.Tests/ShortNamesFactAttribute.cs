using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>
/// A test that needs Windows to give a folder with an accented letter a short 8.3 name. It is skipped (not passed) on Linux and on a drive with
/// 8.3 names turned off, so a run that could not cover it says so.
/// </summary>
public sealed class ShortNamesFactAttribute : FactAttribute
{
    public ShortNamesFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) { Skip = "Windows only"; return; }
        string probe = Path.Combine(Path.GetTempPath(), "romm-probe-é-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(probe);
            if (AsciiLaunchPath.ShortPathOf(probe) is null) Skip = "This drive gives folders no short 8.3 names";
        }
        finally { try { Directory.Delete(probe); } catch (IOException) { } }
    }
}
