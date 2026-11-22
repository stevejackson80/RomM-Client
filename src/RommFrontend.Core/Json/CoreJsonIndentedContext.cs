using System.Text.Json.Serialization;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Json;

/// <summary>Files meant to be read by a person too (settings, save sync records), written indented.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(GlobalSettings))]
[JsonSerializable(typeof(AccountIndex))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(List<SaveSyncService.PendingGame>))]
[JsonSerializable(typeof(Dictionary<string, SyncRecord>))]
internal sealed partial class CoreJsonIndentedContext : JsonSerializerContext;
