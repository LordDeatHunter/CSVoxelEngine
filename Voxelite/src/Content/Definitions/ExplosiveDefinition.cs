namespace VoxelEngine.Content.Definitions;

/// <summary>The <c>explosive</c> object of a block or an item (<see cref="ExplosiveProfile"/>): <c>radius</c> in blocks,
/// <c>damage</c> at the center and <c>fuse</c> in seconds, all required; an item also names the sprite it flies as,
/// <c>litTexture</c>, whose glow mask is the file of its name in <c>items_emissive/</c>.</summary>
public sealed class ExplosiveDefinition
{
    public float? Radius { get; set; }
    public int? Damage { get; set; }
    public float? Fuse { get; set; }
    public string? LitTexture { get; set; }
}
