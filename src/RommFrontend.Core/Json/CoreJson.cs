using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace RommFrontend.Core.Json;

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
