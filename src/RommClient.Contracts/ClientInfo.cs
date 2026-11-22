namespace RommClient.Contracts;

/// <summary>Which copy of the app is sending, so a report can be matched to a version. Nothing that names the player.</summary>
public sealed class ClientInfo
{
    /// <summary>The app's version, for example "0.8.3" ("website" for a report made on the website).</summary>
    public string AppVersion { get; set; } = "";

    /// <summary>The operating system, for example "Windows 11 (10.0.26100)".</summary>
    public string Os { get; set; } = "";

    /// <summary>The processor architecture, for example "X64".</summary>
    public string Architecture { get; set; } = "";
}
