using System.Xml.Linq;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Cemu opens a modal "Getting started" window the first time it runs (when it has no settings.xml), asking for a game folder
/// and graphic packs and waiting for a click: a game started from a controller would never get past it. If settings.xml
/// already exists Cemu skips that window and creates or repairs its Wii U storage itself, so a minimal file written before the
/// first start is all that is needed. It is only ever created, never changed: after that it is Cemu's (and the player's).
/// </summary>
public static class CemuSetup
{
    public static string SettingsFile(string portableDir) => Path.Combine(portableDir, "settings.xml");

    /// <summary>The first-start file: everything not named takes Cemu's default. Update checks are off, as the app installs Cemu itself.</summary>
    internal const string MinimalSettings =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
        "<content>\n" +
        "\t<check_update>false</check_update>\n" +
        "\t<receive_untested_updates>false</receive_untested_updates>\n" +
        "\t<use_discord_presence>false</use_discord_presence>\n" +
        "\t<Audio>\n" +
        "\t\t<TVDevice>default</TVDevice>\n" +
        "\t\t<TVVolume>100</TVVolume>\n" +
        "\t</Audio>\n" +
        "</content>\n";

    public static void EnsureSettings(string portableDir)
    {
        Directory.CreateDirectory(portableDir);
        string file = SettingsFile(portableDir);
        if (!File.Exists(file)) File.WriteAllText(file, MinimalSettings, new System.Text.UTF8Encoding(false));
        else EnsureAudio(file);
        EnsureNoDiscord(file);
    }

    /// <summary>The app has its own Discord presence, which a second one from Cemu would fight with: Cemu's is switched off at every launch.</summary>
    internal static void EnsureNoDiscord(string file)
    {
        try
        {
            XDocument doc = System.Xml.Linq.XDocument.Load(file, System.Xml.Linq.LoadOptions.PreserveWhitespace);
            if (doc.Root is not { } root) return;
            XElement? e = root.Element("use_discord_presence");
            if (e is not null && e.Value.Trim() == "false") return;
            Set(root, "use_discord_presence", "false");
            doc.Save(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException) { }
    }

    /// <summary>Cemu's own default is no sound device and a volume of 20%, so a first game plays in silence. Cemu's TV output is pointed at the
    /// system's default device (at full volume, if it still has Cemu's 20%) while it has no device; once it has one the file is left alone.</summary>
    internal static void EnsureAudio(string file)
    {
        try
        {
            XDocument doc = System.Xml.Linq.XDocument.Load(file, System.Xml.Linq.LoadOptions.PreserveWhitespace);
            if (doc.Root is not { } root) return;
            XElement? audio = root.Element("Audio");
            if (!string.IsNullOrEmpty(audio?.Element("TVDevice")?.Value)) return;
            if (audio is null) { audio = new System.Xml.Linq.XElement("Audio"); root.Add(audio); }
            Set(audio, "TVDevice", "default");
            XElement? volume = audio.Element("TVVolume");
            if (volume is null || volume.Value.Trim() == "20") Set(audio, "TVVolume", "100");
            doc.Save(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException) { }
    }

    private static void Set(System.Xml.Linq.XElement parent, string name, string value)
    {
        XElement? e = parent.Element(name);
        if (e is null) parent.Add(new System.Xml.Linq.XElement(name, value)); else e.Value = value;
    }

    /// <summary>
    /// The Wii U platform's firmware on the server is Cemu's <c>keys.txt</c> (the keys that decrypt disc images). Cemu reads it from its
    /// data folder, where it starts with only an example key, so the server's file is copied over it whenever it differs.
    /// </summary>
    public static void InstallKeys(IEnumerable<string> biosFiles, string portableDir)
    {
        string? keys = biosFiles.FirstOrDefault(f => string.Equals(Path.GetFileName(f), "keys.txt", StringComparison.OrdinalIgnoreCase));
        if (keys is null || !File.Exists(keys)) return;
        Directory.CreateDirectory(portableDir);
        string dest = Path.Combine(portableDir, "keys.txt");
        if (!File.Exists(dest) || !File.ReadAllBytes(dest).AsSpan().SequenceEqual(File.ReadAllBytes(keys)))
            File.Copy(keys, dest, overwrite: true);
    }
}
