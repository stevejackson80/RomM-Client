using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for window size setting.</summary>
public sealed class WindowSizeSettingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-window-size-" + Guid.NewGuid().ToString("N"));

    public WindowSizeSettingTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public void The_size_of_the_window_is_kept_for_every_account_and_every_start()
    {
        SettingsStore store = new(Path.Combine(_root, "settings.json"), Path.Combine(_root, "app.json"));
        AppSettings settings = store.Load();
        Assert.Equal(0, settings.WindowWidth);   // not set yet: the window keeps its built-in size
        settings.WindowWidth = 1234;
        settings.WindowHeight = 765;
        store.Save(settings);

        AppSettings other = new SettingsStore(Path.Combine(_root, "other.json"), Path.Combine(_root, "app.json")).Load();   // another account, same app
        Assert.Equal(1234, other.WindowWidth);
        Assert.Equal(765, other.WindowHeight);
    }
}
