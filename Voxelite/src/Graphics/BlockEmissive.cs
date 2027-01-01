namespace VoxelEngine.Graphics;

/// <summary>
/// A block's <c>emissive</c> JSON: how strongly its textures glow on their own, and optionally which of
/// its face tiles do (a waystone's runes, not its stone). <see cref="TileMaterials"/> spreads it onto
/// the tiles at bake time; the per-texel mask comes from <c>assets/textures/blocks_emissive/</c>, where a
/// tile with no file glows whole.
/// </summary>
/// <param name="Strength">Multiplier on the texel color that is added as self-lit light: above 0 and at
/// most <see cref="MaxStrength"/>.</param>
/// <param name="Tiles">The tile names that glow, each one of the block's own face tiles; null for all of them.</param>
public sealed record BlockEmissive(float Strength, string[]? Tiles)
{
    /// <summary>Largest strength any emissive (block, item or entity) may declare.</summary>
    public const float MaxStrength = 8f;
}
