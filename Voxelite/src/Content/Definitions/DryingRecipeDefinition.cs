namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/recipes/dry/&lt;name&gt;.json</c>: what a drying rack dries.</summary>
public sealed class DryingRecipeDefinition
{
    /// <summary>The item or block hung up. A recipe names this or <see cref="Tag"/>.</summary>
    public string? Input { get; set; }

    /// <summary>A tag in place of <see cref="Input"/>: the recipe stands once for every member.</summary>
    public string? Tag { get; set; }

    /// <summary>What it dries into, one for one; required.</summary>
    public string? Result { get; set; }

    /// <summary>Seconds it hangs in the open until it is dry; required, above 0.</summary>
    public float? Seconds { get; set; }

    /// <summary>How much of a rack's <c>capacity</c> one piece takes up, 1..16; required.</summary>
    public int? Weight { get; set; }

    /// <summary>What each piece takes before it starts; optional.</summary>
    public CatalystDefinition? Catalyst { get; set; }

    /// <summary>The <c>"catalyst"</c> object: <c>{"item": "item/salt", "count": 2}</c>.</summary>
    public sealed class CatalystDefinition
    {
        /// <summary>The item rubbed in, one a right-click; required.</summary>
        public string? Item { get; set; }

        /// <summary>How many each piece takes, 1..255; required.</summary>
        public int? Count { get; set; }
    }
}
