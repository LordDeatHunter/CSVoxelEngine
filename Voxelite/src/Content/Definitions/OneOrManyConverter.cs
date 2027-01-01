using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoxelEngine.Content.Definitions;

/// <summary>Reads a JSON field that may hold one object or an array of them as an array (a blade's <c>onHit</c>: one
/// effect, or several a hit puts on together). Read-only: content is never written back.</summary>
internal sealed class OneOrManyConverter<T> : JsonConverter<T[]>
{
    public override T[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartArray)
            return [JsonSerializer.Deserialize<T>(ref reader, options)!];
        var items = new List<T>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            items.Add(JsonSerializer.Deserialize<T>(ref reader, options)!);
        return items.ToArray();
    }

    public override void Write(Utf8JsonWriter writer, T[] value, JsonSerializerOptions options) =>
        throw new NotSupportedException("Content definitions are read, never written.");
}
