using System.Collections.Generic;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// The <c>voice</c> object of an entity: what it sounds like besides being hit and dying. Compiled by
/// <see cref="VoiceParser"/> into an <see cref="Entities.Voices.EntityVoice"/>. Every part is optional.
/// </summary>
public sealed class VoiceDefinition
{
    /// <summary>What the nearest waking one says now and then.</summary>
    public IdleDefinition? Idle { get; set; }

    /// <summary>A loop heard round each of them.</summary>
    public HumDefinition? Hum { get; set; }

    /// <summary>The loop of a flyer's wings.</summary>
    public WingsDefinition? Wings { get; set; }

    /// <summary>The sounds of its action clips, by the clip's name: one object or an array of them (a bow drawn, then
    /// let go; <see cref="OneOrManyConverter{T}"/>).</summary>
    public Dictionary<string, ClipDefinition[]>? Clips { get; set; }

    /// <summary><c>{"sfx": "yeti_growl", "every": [9, 24], "range": 26, "volume": 1}</c>.</summary>
    public sealed class IdleDefinition
    {
        /// <summary>The sound group.</summary>
        public string? Sfx { get; set; }

        /// <summary>The shortest and the longest time between two calls, in seconds.</summary>
        public float[]? Every { get; set; }

        /// <summary>How near the listener one must be to be heard, in blocks.</summary>
        public float? Range { get; set; }

        /// <summary>0..1 of the clip's level; omitted is 1.</summary>
        public float? Volume { get; set; }
    }

    /// <summary><c>{"sfx": "frost_wisp_hum", "range": 14, "volume": 1}</c>; the group's first clip must loop.</summary>
    public sealed class HumDefinition
    {
        /// <summary>The sound group.</summary>
        public string? Sfx { get; set; }

        /// <summary>How far it is heard, in blocks.</summary>
        public float? Range { get; set; }

        /// <summary>0..1 of the clip's level; omitted is 1.</summary>
        public float? Volume { get; set; }
    }

    /// <summary><c>{"sfx": "wasp_buzz", "chaseSfx": "wasp_buzz_angry", "range": 36, "volume": 0.9, "chaseVolume": 1, "pitch": [0.94, 1.3]}</c>;
    /// each group's first clip must loop.</summary>
    public sealed class WingsDefinition
    {
        /// <summary>The sound group.</summary>
        public string? Sfx { get; set; }

        /// <summary>The group while it is after somebody; omitted is <see cref="Sfx"/>.</summary>
        public string? ChaseSfx { get; set; }

        /// <summary>How far it is heard, in blocks.</summary>
        public float? Range { get; set; }

        /// <summary>0..1 of the clip's level; omitted is 1.</summary>
        public float? Volume { get; set; }

        /// <summary>The volume while it is after somebody; omitted is <see cref="Volume"/>.</summary>
        public float? ChaseVolume { get; set; }

        /// <summary>The pitch hanging in the air and in a dash; at its cruise speed it is 1, as recorded.</summary>
        public float[]? Pitch { get; set; }
    }

    /// <summary><c>{"sfx": "yeti_swing", "event": "impact", "at": -0.3}</c>: <see cref="At"/> seconds into the clip, or from
    /// the clip's <see cref="Event"/> (before it when negative).</summary>
    public sealed class ClipDefinition
    {
        /// <summary>The sound group.</summary>
        public string? Sfx { get; set; }

        /// <summary>The timeline event of the clip the sound goes with; omitted is the clip's start.</summary>
        public string? Event { get; set; }

        /// <summary>Seconds after that moment; omitted is 0.</summary>
        public float? At { get; set; }

        /// <summary>0..1 of the clip's level; omitted is 1.</summary>
        public float? Volume { get; set; }

        /// <summary>How fast it is played, so one group serves a family: below 1 for a bigger kind, above for a smaller one;
        /// omitted is 1, as recorded.</summary>
        public float? Pitch { get; set; }

        /// <summary>The attack variant it belongs to (<see cref="Entities.RealmMob.CurrentVariant"/>), where several attacks
        /// share the clip (a spider's bite and its web); omitted is all of them.</summary>
        public int? Attack { get; set; }
    }
}
