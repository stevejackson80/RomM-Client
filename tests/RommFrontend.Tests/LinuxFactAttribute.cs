namespace RommFrontend.Tests;

/// <summary>A test that needs a real Linux system (it runs a shell script); it is skipped elsewhere.</summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux()) Skip = "Linux only";
    }
}
