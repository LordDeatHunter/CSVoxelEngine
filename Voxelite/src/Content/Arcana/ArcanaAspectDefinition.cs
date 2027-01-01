using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The JSON shape of an aspect file (<c>assets/data/arcana/aspects/&lt;id&gt;.json</c>) and of a fusion file
/// (<c>fusions/&lt;id&gt;.json</c>), which gives <see cref="Parents"/> instead of a group, opposite, studies and heart.
/// <see cref="ArcanaLoader"/> compiles it into an <see cref="ArcanaAspect"/>.
/// </summary>
public sealed class ArcanaAspectDefinition
{
    public string? Name { get; set; }

    /// <summary>The word a spell name puts before the form's noun.</summary>
    public string? Adjective { get; set; }

    public string? Description { get; set; }

    /// <summary><c>#RRGGBB</c>.</summary>
    public string? Color { get; set; }

    /// <summary><c>everyday</c>, <c>force</c>, <c>oddity</c> or <c>worldly</c>; base aspects only.</summary>
    public string? Group { get; set; }

    /// <summary>The opposite aspect's id, which must name this one back; omitted when it has none; base aspects only.</summary>
    public string? Opposite { get; set; }

    /// <summary>Different things to study to learn it; base aspects only.</summary>
    public int? Studies { get; set; }

    /// <summary><c>health</c> to pay a spell holding it with health; omitted is mana.</summary>
    public string? Pay { get; set; }

    /// <summary>The form as a heart; base aspects only.</summary>
    public HeartDefinition? Heart { get; set; }

    /// <summary>Trait id to strength: what it adds as a ring orb.</summary>
    public Dictionary<string, int>? Ring { get; set; }

    public GreaterDefinition? Greater { get; set; }

    /// <summary>The two base aspects a fusion is made of, the first giving its heart form; fusions only.</summary>
    public string[]? Parents { get; set; }

    /// <summary>The <c>heart</c> object.</summary>
    public sealed class HeartDefinition
    {
        public string? Form { get; set; }
        public string? Noun { get; set; }
        public string? Text { get; set; }
        public string? Self { get; set; }
        public bool? Held { get; set; }
        public float? Cost { get; set; }
        public float? Power { get; set; }
        public float? Reach { get; set; }
        public float? Size { get; set; }
        public float? Duration { get; set; }

        /// <summary>The trait ids the heart's text already says (a pulse "passes through walls"), so a description
        /// does not say them twice.</summary>
        public string[]? Says { get; set; }
    }

    /// <summary>The <c>greater</c> object.</summary>
    public sealed class GreaterDefinition
    {
        /// <summary>Greater-carrying things to study; base aspects only.</summary>
        public int? Studies { get; set; }

        /// <summary>Trait id to strength: what the greater orb adds.</summary>
        public Dictionary<string, int>? Adds { get; set; }

        public string? Text { get; set; }
    }
}
