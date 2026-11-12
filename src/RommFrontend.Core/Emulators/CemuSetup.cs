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
        "</content>\n";

    public static void EnsureSettings(string portableDir)
    {
        Directory.CreateDirectory(portableDir);
        var file = SettingsFile(portableDir);
        if (!File.Exists(file)) File.WriteAllText(file, MinimalSettings, new System.Text.UTF8Encoding(false));
    }
}
