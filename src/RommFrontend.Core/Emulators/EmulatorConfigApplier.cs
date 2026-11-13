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

    /// <summary>Sets elements in an XML settings file, creating any that are missing and leaving everything else (including its layout) as it was.</summary>
    private static void WriteXml(string path, IReadOnlyList<ConfigWrite> writes)
    {
        var doc = File.Exists(path)
            ? System.Xml.Linq.XDocument.Load(path, System.Xml.Linq.LoadOptions.PreserveWhitespace)
            : new System.Xml.Linq.XDocument(new System.Xml.Linq.XDeclaration("1.0", "UTF-8", null), new System.Xml.Linq.XElement("content"));
        var root = doc.Root ?? throw new InvalidDataException($"{path} has no root element.");
        foreach (var w in writes)
        {
            var parent = root;
            foreach (var part in w.Section.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                var child = parent.Element(part);
                if (child is null) { child = new System.Xml.Linq.XElement(part); parent.Add(child); }
                parent = child;
            }
            var element = parent.Element(w.Key);
            if (element is null) { element = new System.Xml.Linq.XElement(w.Key); parent.Add(element); }
            element.Value = w.Value;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        doc.Save(path);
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
            case ConfigFormat.Xml:
                WriteXml(path, writes);
                break;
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
