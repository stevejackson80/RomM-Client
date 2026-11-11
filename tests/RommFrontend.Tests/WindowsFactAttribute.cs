namespace RommFrontend.Tests;

/// <summary>A test that exercises Windows-only behaviour (a Windows executable, short file names); it is skipped elsewhere.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Windows only";
    }
}
