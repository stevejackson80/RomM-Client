using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RommFrontend.Core.Storage;

public sealed class AppSettings
{
    public string ServerUrl { get; set; } = "";
    public string Username { get; set; } = "";
    /// <summary>DPAPI-protected (current user) base64 password or API token.</summary>
    public string? ProtectedSecret { get; set; }
    /// <summary>True when the secret is a RomM client API token rather than a password.</summary>
    public bool SecretIsToken { get; set; }
    public bool Fullscreen { get; set; } = true;
    public bool AutoSyncOnStart { get; set; } = true;
    /// <summary>Play a game's soundtrack automatically when it is selected (and stop when you move to another game).</summary>
    public bool AutoplaySoundtrack { get; set; } = true;
    /// <summary>This computer's entry in the server's device list (issued by the server for the logged-in user).</summary>
    public string DeviceId { get; set; } = "";
    /// <summary>The server (and user) <see cref="DeviceId"/> was issued by; a different one means registering again.</summary>
    public string DeviceOwner { get; set; } = "";
    /// <summary>Overrides the default data root; null = "data" folder next to the executable.</summary>
    public string? DataRoot { get; set; }
    /// <summary>Extra args per emulator id, e.g. "retroarch" -> "--verbose".</summary>
    public Dictionary<string, string> ExtraArgs { get; set; } = new();
    /// <summary>Platform slug -> emulator id override.</summary>
    public Dictionary<string, string> EmulatorOverrides { get; set; } = new();

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServerUrl) && ProtectedSecret != null;

    public string? GetSecret()
    {
        if (ProtectedSecret is null) return null;
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(ProtectedSecret), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (CryptographicException) { return null; }
    }

    public void SetSecret(string secret) =>
        ProtectedSecret = Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser));
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _file;

    public SettingsStore(string file) => _file = file;

    /// <summary>Default location of the bootstrap settings file (before a DataRoot override is known).</summary>
    public static string DefaultFile => new AppPaths().SettingsFile;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_file))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file)) ?? new();
        }
        catch (JsonException) { }
        return new();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, _file, overwrite: true);
    }
}
