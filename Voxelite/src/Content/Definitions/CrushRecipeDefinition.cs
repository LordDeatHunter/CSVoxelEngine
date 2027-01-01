namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/recipes/crush/&lt;name&gt;.json</c>.</summary>
public sealed class CrushRecipeDefinition
{
    /// <summary>Crushable input id, e.g. <c>item/malachite_ore</c>.</summary>
    public string? Input { get; set; }

    /// <summary>A tag in place of <see cref="Input"/>: every member crushes alike (<c>bones</c>, for bone meal). Crush recipes
    /// only.</summary>
    public string? Tag { get; set; }

    /// <summary>How many of <see cref="Input"/> one unit of work takes, default 1; spring coiler, cutter, spinning wheel
    /// and loom recipes only (two lengths of wire a spring).</summary>
    public int? InputCount { get; set; }

    /// <summary>How many whole turns of the station one unit takes; spinning wheel and loom recipes only, which must
    /// name it.</summary>
    public int? Turns { get; set; }

    /// <summary>The model whose growing parts the station shows while it works this recipe (its fiber and yarn, its warp
    /// and cloth), e.g. <c>block/spinning_wheel_spider_silk</c>; spinning wheel and loom recipes only, omitted means the
    /// station's own.</summary>
    public string? Model { get; set; }

    /// <summary>A mix in place of <see cref="Input"/>: every ingredient with its count one unit takes, the first the
    /// main one (black powder: saltpeter, sulfur and charcoal). Crush recipes only, and only with
    /// <see cref="MachineOnly"/>: a quern grinds one thing at a time.</summary>
    public IngredientDefinition[]? Ingredients { get; set; }

    /// <summary>Whether only a powered crusher (the stamp mill) works the recipe, never the quern or a hammer's blow:
    /// the crushing tier of the recipe. Crush recipes only; default false.</summary>
    public bool? MachineOnly { get; set; }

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

    /// <summary>One ingredient of a mix: an id and how many a unit takes, default 1.</summary>
    public sealed class IngredientDefinition
    {
        public string? Item { get; set; }

        public int? Count { get; set; }
    }

    /// <summary>One byproduct: an id and how many, default 1.</summary>
    public sealed class ByproductDefinition
    {
        public string? Item { get; set; }

        public int? Count { get; set; }
    }
}
