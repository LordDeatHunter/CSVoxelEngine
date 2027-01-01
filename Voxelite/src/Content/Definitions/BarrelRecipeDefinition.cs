namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/recipes/barrel/&lt;name&gt;.json</c>.</summary>
public sealed class BarrelRecipeDefinition
{
    /// <summary>The liquid it soaks in: a world fluid (<c>water</c>) or a cold molten material (<c>tannin</c>).</summary>
    public string? Liquid { get; set; }

    /// <summary>Milliliters of <see cref="Liquid"/> one unit of the input uses up.</summary>
    public int? LiquidMl { get; set; }

    /// <summary>What is put in, e.g. <c>item/bark</c>; one recipe an input.</summary>
    public string? Input { get; set; }

    /// <summary>The liquid it makes, for a recipe that changes the liquid. A recipe has this or <see cref="Result"/>.</summary>
    public string? ResultLiquid { get; set; }

    /// <summary>Milliliters of <see cref="ResultLiquid"/> one unit makes, at most <see cref="LiquidMl"/> (its default).</summary>
    public int? ResultMl { get; set; }

    /// <summary>What the input becomes, e.g. <c>item/leather</c>.</summary>
    public string? Result { get; set; }

    /// <summary>How many of <see cref="Result"/> one unit gives. Default 1.</summary>
    public int? Count { get; set; }

    /// <summary>Seconds a run takes, however many units soak together.</summary>
    public float? Seconds { get; set; }

    /// <summary>What the barrel is doing meanwhile, for its bar: <c>Tanning</c>.</summary>
    public string? Working { get; set; }

    /// <summary>What a player is told to do, for the steps to a recipe: <c>Tan</c>.</summary>
    public string? Verb { get; set; }
}
