using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for install mode.</summary>
public sealed class InstallModeTests : IDisposable
{
    private readonly string _app = Path.Combine(Path.GetTempPath(), "romm-install-" + Guid.NewGuid().ToString("N"));
    private static readonly string LocalData = Path.Combine(Path.GetTempPath(), "local-data");

    public InstallModeTests() => Directory.CreateDirectory(_app);
    public void Dispose() { try { Directory.Delete(_app, true); } catch { } }

    private static string? NoEnvironment(string name) => null;

    [Fact]
    public void Without_a_marker_the_data_sits_next_to_the_program_so_a_portable_copy_stays_self_contained()
    {
        Assert.Equal(Path.Combine(_app, "data"), AppPaths.ResolveRoot(_app, NoEnvironment, LocalData));
    }

    [Fact]
    public void An_installer_marker_moves_the_data_to_the_per_user_folder()
    {
        File.WriteAllText(Path.Combine(_app, AppPaths.InstalledMarker), "");
        Assert.Equal(Path.Combine(LocalData, "RomM-Client"), AppPaths.ResolveRoot(_app, NoEnvironment, LocalData));
    }

    [Fact]
    public void The_environment_variable_wins_over_everything()
    {
        File.WriteAllText(Path.Combine(_app, AppPaths.InstalledMarker), "");
        string custom = Path.Combine(Path.GetTempPath(), "custom-data");
        Assert.Equal(custom, AppPaths.ResolveRoot(_app, n => n == AppPaths.DataDirVariable ? custom : null, LocalData));
    }

    [Fact]
    public void A_marker_with_no_per_user_folder_available_falls_back_to_the_program_folder()
    {
        File.WriteAllText(Path.Combine(_app, AppPaths.InstalledMarker), "");
        Assert.Equal(Path.Combine(_app, "data"), AppPaths.ResolveRoot(_app, NoEnvironment, ""));
    }
}
