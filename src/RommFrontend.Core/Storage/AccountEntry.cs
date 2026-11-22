namespace RommFrontend.Core.Storage;

/// <summary>One saved sign-in: a user on a RomM server. Its secret and settings live in its own settings file.</summary>
public sealed class AccountEntry
{
    public string Id { get; set; } = "";
    public string ServerUrl { get; set; } = "";
    /// <summary>The name used to sign in (empty for an API token).</summary>
    public string Username { get; set; } = "";
    /// <summary>The name the server shows for the user, learned after the first connection.</summary>
    public string DisplayName { get; set; } = "";
    /// <summary>True when the account's picture has been saved to its folder.</summary>
    public bool HasAvatar { get; set; }
    /// <summary>
    /// The account that was in use before accounts existed keeps everything where it was (the data folder itself), so nothing
    /// is moved when the app is updated. Every other account gets a folder of its own.
    /// </summary>
    public bool IsOriginal { get; set; }

    public string Label => !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName : !string.IsNullOrWhiteSpace(Username) ? Username : "API token";
    public string Host => Uri.TryCreate(ServerUrl, UriKind.Absolute, out Uri? u) ? u.Authority : ServerUrl;
}
