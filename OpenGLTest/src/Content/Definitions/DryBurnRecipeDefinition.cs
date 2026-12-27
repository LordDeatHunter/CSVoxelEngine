namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/recipes/dry_burn/&lt;name&gt;.json</c>.</summary>
public sealed class DryBurnRecipeDefinition
{
    /// <summary>The input, e.g. <c>item/coal</c>. A recipe names this or <see cref="Tag"/>.</summary>
    public string? Input { get; set; }

    /// <summary>A tag in place of <see cref="Input"/>: the recipe stands once for every member.</summary>
    public string? Tag { get; set; }

    /// <summary>Units of the input in one charge, 1..64. Default 1.</summary>
    public int? InputCount { get; set; }

    /// <summary>What a charge becomes, e.g. <c>item/coke</c>.</summary>
    public string? Result { get; set; }

    /// <summary>How many of the result a charge gives. Default 1.</summary>
    public int? Count { get; set; }

    /// <summary>Seconds of fire a charge adds to its batch.</summary>
    public float? Seconds { get; set; }

    /// <summary>Milliliters of the oven's liquid a charge sweats out. Default 0.</summary>
    public int? LiquidMl { get; set; }
}
