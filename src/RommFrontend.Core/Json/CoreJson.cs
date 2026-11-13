using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Json;

/// <summary>Body of the "this device now has that save" call (a named type, since source generation can't do anonymous ones).</summary>
internal sealed class SaveDownloadedBody
{
    [JsonPropertyName("device_id")] public string DeviceId { get; set; } = "";
    [JsonPropertyName("content_hash")] public string? ContentHash { get; set; }
}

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

/// <summary>Files meant to be read by a person too (settings, save sync records), written indented.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(GlobalSettings))]
[JsonSerializable(typeof(AccountIndex))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(List<SaveSyncService.PendingGame>))]
[JsonSerializable(typeof(Dictionary<string, SyncRecord>))]
internal sealed partial class CoreJsonIndentedContext : JsonSerializerContext;

/// <summary>
/// JSON without reflection, so the app can be compiled ahead of time. Types are looked up by their generated metadata;
/// a type missing from the contexts above fails loudly the first time it is used (and in the tests).
/// </summary>
internal static class CoreJson
{
    private static JsonTypeInfo<T> Info<T>(JsonSerializerContext context) =>
        context.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
        ?? throw new InvalidOperationException($"{typeof(T).Name} is not registered for JSON serialization.");

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize(json, Info<T>(CoreJsonContext.Default));

    public static T? DeserializeIndented<T>(string json) => JsonSerializer.Deserialize(json, Info<T>(CoreJsonIndentedContext.Default));

    public static T? ToObject<T>(this JsonElement element) => element.Deserialize(Info<T>(CoreJsonContext.Default));

    public static ValueTask<T?> DeserializeAsync<T>(Stream stream, CancellationToken ct) =>
        JsonSerializer.DeserializeAsync(stream, Info<T>(CoreJsonContext.Default), ct);

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Info<T>(CoreJsonContext.Default));

    public static string SerializeIndented<T>(T value) => JsonSerializer.Serialize(value, Info<T>(CoreJsonIndentedContext.Default));
}
