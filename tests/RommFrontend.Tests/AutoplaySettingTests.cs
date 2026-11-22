using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for autoplay setting.</summary>
public sealed class AutoplaySettingTests
{
    [Fact]
    public void Autoplay_is_on_by_default_and_survives_settings_files_written_before_it_existed()
    {
        Assert.True(new RommFrontend.Core.Storage.AppSettings().AutoplaySoundtrack);

        string file = Path.Combine(Path.GetTempPath(), "romm-set-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, "{\"ServerUrl\":\"http://x\",\"Fullscreen\":true}"); // an older file: no AutoplaySoundtrack key
            Assert.True(new RommFrontend.Core.Storage.SettingsStore(file).Load().AutoplaySoundtrack);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Turning_autoplay_off_is_remembered()
    {
        string file = Path.Combine(Path.GetTempPath(), "romm-set-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            SettingsStore store = new(file);
            store.Save(new RommFrontend.Core.Storage.AppSettings { AutoplaySoundtrack = false });
            Assert.False(store.Load().AutoplaySoundtrack);
        }
        finally { File.Delete(file); }
    }
}
