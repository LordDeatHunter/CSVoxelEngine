using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// A block's <c>contactDamage</c> JSON: what a body touching it takes (<c>BlockFieldRules.ParseContact</c> turns it into a
/// <see cref="Blocks.ContactProfile"/>). Written as a bare number (a cactus: that much damage to a player every
/// <see cref="Entities.ContactDamage.TickSeconds"/> while the touch lasts) or as an object naming <c>damage</c> and any of
/// <c>seconds</c>, <c>whileMoving</c>, <c>hurtsMobs</c>, <c>effect</c> and <c>effectSeconds</c> (thorns).
/// </summary>
[JsonConverter(typeof(ContactDamageConverter))]
public sealed class ContactDamageDefinition
{
    /// <summary>Damage of one prick, a whole number in 0..100; 0 is harmless.</summary>
    public float Damage { get; set; }

    /// <summary>Seconds between two pricks; default <see cref="Entities.ContactDamage.TickSeconds"/>.</summary>
    public float? Seconds { get; set; }

    /// <summary>Whether only a body moving inside the cell is pricked (thorns); default false: a mere touch is enough.</summary>
    public bool? WhileMoving { get; set; }

    /// <summary>Whether mobs are pricked too, except the <c>thornProof</c> ones; default false: players only.</summary>
    public bool? HurtsMobs { get; set; }

    /// <summary>The status effect a prick applies; default none.</summary>
    public string? Effect { get; set; }

    /// <summary>How long that effect lasts, in seconds; default the effect's own duration.</summary>
    public float? EffectSeconds { get; set; }

    private sealed class ContactDamageConverter : JsonConverter<ContactDamageDefinition>
    {
        public override ContactDamageDefinition? Read(ref Utf8JsonReader reader, Type typeToConvert,
            JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.Number:
                    return new ContactDamageDefinition { Damage = reader.GetSingle() };
                case JsonTokenType.StartObject:
                {
                    var fields = JsonSerializer.Deserialize<Fields>(ref reader, options)!;
                    return new ContactDamageDefinition
                    {
                        Damage = fields.Damage ?? throw new JsonException("contactDamage as an object needs a damage."),
                        Seconds = fields.Seconds, WhileMoving = fields.WhileMoving, HurtsMobs = fields.HurtsMobs,
                        Effect = fields.Effect, EffectSeconds = fields.EffectSeconds,
                    };
                }
                default:
                    throw new JsonException("contactDamage is a number or an object.");
            }
        }

        public override void Write(Utf8JsonWriter writer, ContactDamageDefinition value, JsonSerializerOptions options) =>
            throw new NotSupportedException("Content definitions are read, never written.");

        // The object form, read by the default converter (the outer type would recurse into this one)
        private sealed class Fields
        {
            public float? Damage { get; set; }
            public float? Seconds { get; set; }
            public bool? WhileMoving { get; set; }
            public bool? HurtsMobs { get; set; }
            public string? Effect { get; set; }
            public float? EffectSeconds { get; set; }
        }
    }
}
