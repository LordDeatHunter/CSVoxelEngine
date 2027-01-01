namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of an entity's <c>foliage</c>: the leaves painted on its skin, which take the tint of the place it
/// stands in.</summary>
public sealed class FoliageDefinition
{
    /// <summary>The foliage color the skin's leaves are painted in: three integers in 1..255, sRGB.</summary>
    public int[]? Paint { get; set; }

    /// <summary>The model's groups that are nothing but leaves; each must exist.</summary>
    public string[]? Parts { get; set; }
}
