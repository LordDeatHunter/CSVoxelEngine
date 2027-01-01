using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// A block's <c>flammable</c> JSON: how it burns (<c>BurnRules</c> turns it into a <c>BurnProfile</c>). Written as
/// <c>true</c> (kindling: a leaf, a plant, cloth, with the kindling defaults), <c>false</c> (never burns, the opt-out
/// of a wooden block the wood rule would otherwise light), a pair <c>[catch, burn]</c>, or an object naming any of
/// <c>catch</c>, <c>burn</c>, <c>ash</c>, <c>kindling</c> and <c>spills</c>; what is left out takes the default of the
/// block's kind.
/// </summary>
[JsonConverter(typeof(FlammableConverter))]
public sealed class FlammableDefinition
{
    /// <summary>False for the opt-out <c>"flammable": false</c>.</summary>
    public bool Burns { get; set; } = true;

    /// <summary>Whether the file wrote the bare <c>true</c>: kindling with every default.</summary>
    public bool Bare { get; set; }

    /// <summary>How easily a spreading fire lights it, 0..1 (a strike always does).</summary>
    public float? Catch { get; set; }

    /// <summary>Seconds it burns before it is gone.</summary>
    public float? Burn { get; set; }

    /// <summary>The chance it leaves an ash behind, 0..1.</summary>
    public float? Ash { get; set; }

    /// <summary>Whether a fire spell or a burning body lights it (leaves and plants; never worked wood).</summary>
    public bool? Kindling { get; set; }

    /// <summary>Whether it rolls its own loot when it burns away (a crate's contents are never lost).</summary>
    public bool? Spills { get; set; }

    /// <summary>The bare flag, as a file's <c>true</c> or <c>false</c> reads.</summary>
    public static implicit operator FlammableDefinition(bool burns) => new() { Burns = burns, Bare = burns };

    private sealed class FlammableConverter : JsonConverter<FlammableDefinition>
    {
        public override FlammableDefinition? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.True:
                    return new FlammableDefinition { Bare = true };
                case JsonTokenType.False:
                    return new FlammableDefinition { Burns = false };
                case JsonTokenType.StartArray:
                {
                    var pair = JsonSerializer.Deserialize<float[]>(ref reader, options)!;
                    if (pair.Length != 2)
                        throw new JsonException("flammable as an array is the pair [catch, burn].");
                    return new FlammableDefinition { Catch = pair[0], Burn = pair[1] };
                }
                case JsonTokenType.StartObject:
                {
                    var fields = JsonSerializer.Deserialize<Fields>(ref reader, options)!;
                    return new FlammableDefinition
                    {
                        Catch = fields.Catch, Burn = fields.Burn, Ash = fields.Ash, Kindling = fields.Kindling,
                        Spills = fields.Spills,
                    };
                }
                default:
                    throw new JsonException("flammable is true, false, a pair [catch, burn] or an object.");
            }
        }

        public override void Write(Utf8JsonWriter writer, FlammableDefinition value, JsonSerializerOptions options) =>
            throw new NotSupportedException("Content definitions are read, never written.");

        // The object form, read by the default converter (the outer type would recurse into this one)
        private sealed class Fields
        {
            public float? Catch { get; set; }
            public float? Burn { get; set; }
            public float? Ash { get; set; }
            public bool? Kindling { get; set; }
            public bool? Spills { get; set; }
        }
    }
}
