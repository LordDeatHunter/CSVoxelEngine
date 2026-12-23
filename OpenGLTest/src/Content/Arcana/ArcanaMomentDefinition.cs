using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>The JSON shape of one entry of <c>assets/data/arcana/moments.json</c> (keyed by moment id).</summary>
public sealed class ArcanaMomentDefinition
{
    public string? Name { get; set; }
    public string? Description { get; set; }

    /// <summary>Aspect key (<c>fire</c>, <c>fire+</c>) to amount.</summary>
    public Dictionary<string, int>? Aspects { get; set; }
}
