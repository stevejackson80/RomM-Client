using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Puts the player's choices for settings that have no command-line switch into the emulator's settings file before it starts.
/// The file is shared by every game, so a value written for one game must not stay behind for the next: the app remembers what
/// it last wrote, and when no choice asks for that setting any more it writes the emulator's own default back. A setting the
/// app has never written is never touched, so changes the player makes inside the emulator itself are left alone.
/// </summary>
public static class EmulatorConfigApplier
{
    /// <summary>Writes what is needed for this game. Returns true when the record of what was written changed (and so should be saved).</summary>
    public static bool Apply(AppSettings settings, EmulatorDefinition emulator, LaunchContext ctx)
    {
        if (emulator.ConfigFile is null) return false;

        var writes = new List<ConfigWrite>();
        var recordChanged = false;
        foreach (var r in EmulatorOptionPolicy.Resolve(settings, emulator, ctx.Host, ctx.PlatformSlug, ctx.RomId))
        {
            if (!r.Option.IsConfigOption) continue;
            var key = $"{emulator.Id}|{r.Option.Id}";
            var recorded = settings.AppliedConfigOptions.TryGetValue(key, out var v) ? v : null;

            if (r.Effective is { } chosen)
            {
                if (chosen.Config is { } w) writes.AddRange(w);
                if (recorded != chosen.Value) { settings.AppliedConfigOptions[key] = chosen.Value; recordChanged = true; }
            }
            else if (recorded is not null)
            {
                // nothing asks for it now, but an earlier game did: put the emulator's own default back
                if (r.DefaultChoice?.Config is { } back) writes.AddRange(back);
                settings.AppliedConfigOptions.Remove(key);
                recordChanged = true;
            }
        }
        if (writes.Count > 0) Write(emulator.ConfigFormat, emulator.ConfigFile(ctx), writes);
        return recordChanged;
    }

    public static void Write(ConfigFormat format, string path, IReadOnlyList<ConfigWrite> writes)
    {
        switch (format)
        {
            case ConfigFormat.Flat:
            {
                var cfg = new FlatCfg(path);
                foreach (var w in writes) cfg.Set(w.Key, w.Value);
                cfg.Save();
                break;
            }
            case ConfigFormat.Yaml:
            {
                var yaml = new YamlSettings(path);
                foreach (var w in writes) yaml.Set(w.Section, w.Key, w.Value);
                yaml.Save();
                break;
            }
            default:
            {
                var ini = new IniFile(path);
                foreach (var w in writes)
                {
                    // A Qt settings file stores whether each value is the default next to the value; a written one is not.
                    if (format == ConfigFormat.QtIni) ini.Set(w.Section, w.Key + "\\default", "false");
                    ini.Set(w.Section, w.Key, w.Value);
                }
                ini.Save();
                break;
            }
        }
    }
}
