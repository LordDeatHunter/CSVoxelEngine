using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The JSON shape of a raw source file (<c>assets/data/arcana/sources/&lt;name&gt;.json</c>, <see cref="Things"/>) and of
/// <c>families.json</c> (<see cref="Families"/>).
/// </summary>
public sealed class ArcanaSourcesDefinition
{
    /// <summary>Thing name (a block or item name as recipes write it, or <c>mob/&lt;entity&gt;</c>) to its aspects
    /// (aspect key to amount).</summary>
    public Dictionary<string, Dictionary<string, int>>? Things { get; set; }

    /// <summary>The family rules, first match wins.</summary>
    public List<FamilyDefinition>? Families { get; set; }

    /// <summary>One family rule: exactly one match key and the aspects every thing it matches carries.</summary>
    public sealed class FamilyDefinition
    {
        /// <summary>A tag under <c>assets/data/tags</c> the thing is a member of.</summary>
        public string? Tag { get; set; }

        /// <summary>A block's sound group (<c>hit_rock</c>).</summary>
        public string? Sfx { get; set; }

        /// <summary>The thing's name starts with this.</summary>
        public string? Prefix { get; set; }

        /// <summary>The thing's name ends with this.</summary>
        public string? Suffix { get; set; }

        /// <summary>The thing's name contains this.</summary>
        public string? Contains { get; set; }

        /// <summary>A kind: <c>block</c>, <c>item</c>, <c>fluid</c>, <c>light</c>, <c>flammable</c>, <c>tool</c> or <c>gear</c>.</summary>
        public string? Kind { get; set; }

        public Dictionary<string, int>? Aspects { get; set; }
    }
}
