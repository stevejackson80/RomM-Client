using System.Text.Json;
using System.Text.Json.Serialization;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Json;

/// <summary>Everything read from or sent to the server, and the small files kept on disk (compact).</summary>
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(List<RommPlatform>))]
[JsonSerializable(typeof(List<RommRom>))]
[JsonSerializable(typeof(RommPage<RommRom>))]
[JsonSerializable(typeof(RommRom))]
[JsonSerializable(typeof(List<RommFirmware>))]
[JsonSerializable(typeof(List<RommSave>))]
[JsonSerializable(typeof(RommSave))]
[JsonSerializable(typeof(List<RommState>))]
[JsonSerializable(typeof(RommState))]
[JsonSerializable(typeof(List<RommCollection>))]
[JsonSerializable(typeof(RommStats))]
[JsonSerializable(typeof(List<RommRecommendation>))]
[JsonSerializable(typeof(List<PlaySessionRecord>))]
[JsonSerializable(typeof(PlaySessionIngestPayload))]
[JsonSerializable(typeof(PlaySessionIngestResponse))]
[JsonSerializable(typeof(RomUserWrite))]
[JsonSerializable(typeof(RommRomUser))]
[JsonSerializable(typeof(DeviceRegistration))]
[JsonSerializable(typeof(SaveDownloadedBody))]
[JsonSerializable(typeof(LibrarySnapshot))]
[JsonSerializable(typeof(List<PlaySessionEntry>))]
[JsonSerializable(typeof(List<PlayHistory.Entry>))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;
