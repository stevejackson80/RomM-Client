using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>
/// A test that needs Windows to give a folder with an accented letter a short 8.3 name. It is skipped (not passed) on Linux and on a drive with
/// 8.3 names turned off, so a run that could not cover it says so.
/// </summary>
public sealed class ShortNamesFactAttribute : FactAttribute
{
    // Why such tests can't run here, or null when they can; worked out once per run.
    private static readonly Lazy<string?> Reason = new(FindReason);

    /// <summary>Marks the test skipped, with the reason, when this computer can't give it a short name to work with.</summary>
    public ShortNamesFactAttribute()
    {
        if (Reason.Value is { } reason) Skip = reason;
    }

    private static string? FindReason()
    {
        if (!OperatingSystem.IsWindows()) return "Windows only";
        string probe = Path.Combine(Path.GetTempPath(), "romm-probe-é-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(probe);
            return AsciiLaunchPath.ShortPathOf(probe) is null ? "This drive gives folders no short 8.3 names" : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "The temp folder can't be written to"; }
        finally { try { Directory.Delete(probe); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }
}
