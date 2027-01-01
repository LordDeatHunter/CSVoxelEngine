using VoxelEngine.Content.Stations;

namespace VoxelEngine.Rendering.Actors;

/// <summary>The inside of a vessel's block model a molten pool is drawn in: how wide it is and how high the surface lies
/// empty and full, in blocks over the cell's floor.</summary>
internal readonly record struct PoolBowl(float Width, float Low, float High)
{
    /// <summary>The fired crucible (<c>models/block/crucible.json</c>).</summary>
    internal static readonly PoolBowl Crucible = new(KilnRenderer.CrucibleInnerMax - KilnRenderer.CrucibleInnerMin,
        KilnRenderer.LiquidHeightAt(0f), KilnRenderer.LiquidHeightAt(1f));

    /// <summary>The bucket (<c>models/block/bucket.json</c>), filled to where <c>bucket_filled.json</c> has its liquid.
    /// Its lowest surface already lies high in the pail, so a little of it is seen over the rim.</summary>
    internal static readonly PoolBowl Bucket = new(6f / 16f, 4f / 16f, 8f / 16f);

    /// <summary>The surface's height with the vessel <paramref name="fill01"/> full.</summary>
    internal float HeightAt(float fill01) => MathUtils.Lerp(Low, High, MathUtils.Clamp01(fill01));
}
