namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/recipes/&lt;name&gt;.json</c>.</summary>
public sealed class RecipeDefinition
{
    /// <summary>Result id, e.g. <c>item/primitive_pickaxe</c>.</summary>
    public string? Result { get; set; }

    /// <summary>How many of the result one craft makes; default 1.</summary>
    public int? Count { get; set; }

    /// <summary>What one craft consumes.</summary>
    public IngredientDefinition[]? Ingredients { get; set; }

    /// <summary>
    /// The block the crafter must stand near to craft it, e.g. <c>block/workbench</c> (within
    /// <c>PlayerConfig.CraftingStationReachBlocks</c> of the eye, either half of a two-cell station counting). Null for a
    /// recipe crafted anywhere, by hand.
    /// </summary>
    public string? Station { get; set; }

    /// <summary>
    /// The upgrade the station must carry, by the name its block's <c>upgrades</c> list gives it, e.g. <c>saw</c> or
    /// <c>jaw</c>: the craft needs a station within reach that carries it itself. Only with <see cref="Station"/>; null
    /// for a plain station's recipe.
    /// </summary>
    public string? Upgrade { get; set; }

    /// <summary>
    /// Whether the result, a big machine, is built in the world instead of crafted from the list: its ghost is set down for
    /// free and takes the ingredients part by part. <see cref="Station"/> is then only where an assembler finds it.
    /// </summary>
    public bool Site { get; set; }

    public sealed class IngredientDefinition
    {
        /// <summary>Ingredient id, e.g. <c>item/flint</c>. Mutually exclusive with <see cref="Tag"/>.</summary>
        public string? Item { get; set; }

        /// <summary>
        /// Ingredient tag, e.g. <c>log</c> for "any log" (members come from
        /// <c>assets/data/tags/&lt;name&gt;.json</c>). Mutually exclusive with <see cref="Item"/>.
        /// </summary>
        public string? Tag { get; set; }

        /// <summary>Units consumed per craft; default 1.</summary>
        public int? Count { get; set; }

        /// <summary>
        /// Makes the ingredient a tool the craft uses but does not use up: how many uses of its durability one craft
        /// wears off it (a wirecutter's cut), in place of <see cref="Count"/>. The item needs a <c>durability</c>.
        /// Omitted for an ingredient that is consumed.
        /// </summary>
        public int? Wear { get; set; }

        /// <summary>
        /// Only in a <see cref="Site"/> recipe: the texture names of the result's model (<c>mill_steel</c>) this ingredient
        /// is, so that they turn solid when it is all in. With none in the whole recipe the model is cut into level
        /// slices instead, one per ingredient, the last at the bottom.
        /// </summary>
        public string[]? Shows { get; set; }
    }
}
