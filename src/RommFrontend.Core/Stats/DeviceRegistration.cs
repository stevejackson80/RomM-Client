using System.Text.Json.Serialization;

namespace RommFrontend.Core.Stats;

/// <summary>How this computer introduces itself to the server's device list.</summary>
public sealed class DeviceRegistration
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("platform")] public string Platform { get; set; } = "Windows";
    [JsonPropertyName("client")] public string Client { get; set; } = "RomM Frontend";
    [JsonPropertyName("client_version")] public string? ClientVersion { get; set; }
    [JsonPropertyName("hostname")] public string? Hostname { get; set; }
    /// <summary>If this computer is already registered, reuse that entry rather than adding a duplicate.</summary>
    [JsonPropertyName("allow_existing")] public bool AllowExisting { get; set; } = true;

    public static DeviceRegistration ForThisComputer(string? version) => new()
    {
        Name = Environment.MachineName,
        Hostname = Environment.MachineName,
        ClientVersion = version,
    };
}
