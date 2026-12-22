namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/recipes/crush/&lt;name&gt;.json</c>.</summary>
public sealed class CrushRecipeDefinition
{
    /// <summary>Crushable input id, e.g. <c>item/malachite_ore</c>.</summary>
    public string? Input { get; set; }

    /// <summary>Crushed result id, e.g. <c>item/crushed_copper</c>.</summary>
    public string? Result { get; set; }

    /// <summary>How many of the result one crush makes; default 1.</summary>
    public int? Count { get; set; }

    /// <summary>Further ids one crush throws out beside the result (a vine out of overgrown stone); quern recipes
    /// only, omitted means none.</summary>
    public ByproductDefinition[]? Byproducts { get; set; }

    /// <summary>The sound group the conversion plays in place of its kind's own; water quench recipes only (flour
    /// plops where hot steel hisses), omitted means the kind's.</summary>
    public string? Sfx { get; set; }

    /// <summary>One byproduct: an id and how many, default 1.</summary>
    public sealed class ByproductDefinition
    {
        public string? Item { get; set; }

        public int? Count { get; set; }
    }
}
