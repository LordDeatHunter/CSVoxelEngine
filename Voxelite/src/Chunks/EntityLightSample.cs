using VoxelEngine.Data;
using VoxelEngine.Effects.Lighting;

namespace VoxelEngine.Chunks;

/// <summary>
/// Sun and block light (each 0..1) one entity draw is lit with, plus the
/// <see cref="BlockLightPalette"/> slot of that block light (0, the default warm color, unless a
/// colored lamp lights the cell), fed to the plain world vertex path as per-draw uniforms (see
/// <see cref="EntityLight"/>). <paramref name="Glows"/> marks a draw that is its own light source (molten
/// metal, an ember bed, hot iron): it glows whole, at <c>PostProcessConfig.SelfLitEmissive</c>.
/// </summary>
public readonly record struct EntityLightSample(float Sun, float Block, byte Tint = 0, bool Glows = false)
{
    /// <summary>The <see cref="Vertex"/> defaults: full sun, no block light.</summary>
    public static readonly EntityLightSample Default = new(1f, 0f);

    /// <summary>What <c>Primitives.CreateFlatQuad</c> bakes for the self-lit molten pool, and glowing: the
    /// light of the hot things (the molten pools, the ember beds, hot metal on the anvil).</summary>
    public static readonly EntityLightSample SelfLit = new(1f, 1f, Glows: true);
}
