using System;
using VoxelEngine.WorldGen.Alps;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The hashed mountains as one: the gate that keeps another land form, a landmark or a lake off the rare
/// <see cref="WildMassifs"/>, the common <see cref="CraggyRanges"/>, the <see cref="TrailRanges"/> and the
/// <see cref="AlpineRegions"/>, and the last three's share of the height term. The gates answer from verdicts that never read a height with their own term in
/// it, so a height term's or a lake's verdict may ask.
/// </summary>
internal static class RangeSites
{
    /// <summary>Whether a craggy or a trailed range or an alpine region stands within <paramref name="distance"/> of
    /// (x, z).</summary>
    internal static bool IsRangeNear(float x, float z, float distance) =>
        CraggyRanges.IsNear(x, z, distance) || TrailRanges.IsNear(x, z, distance) || AlpineRegions.IsNear(x, z, distance);

    /// <summary>What the mountains do to column (x, z), whose land without them is <paramref name="land"/>: an alpine
    /// region's own ground, into which a range on its rim runs out, or the range's; without <paramref name="alps"/> the
    /// range's alone.</summary>
    internal static CraggyColumn Sample(float x, float z, float land, in CraggyClimate climate, bool alps)
    {
        var alpine = alps ? AlpineRegions.Sample(x, z, land, climate) : default;
        if (alpine.Fade >= 1f) return alpine;
        var range = RangeAt(x, z, land, climate);
        if (!alpine.Exists) return range;
        if (!range.Exists) return alpine;
        // The column takes the region's share of the way from the range's surface to the region's own
        var under = (range.Apply(land) - land) * (1f - alpine.Fade) / alpine.Fade;
        return alpine with
        {
            Target = alpine.Target + under,
            Surface = alpine.Fade < 0.5f ? range.Surface : alpine.Surface, Alpine = alpine.Fade >= 0.5f,
        };
    }

    // The craggy or the trailed range's effect: the one's that lifts the column higher where their feet meet, but a trail
    // always keeps its floor
    private static CraggyColumn RangeAt(float x, float z, float land, in CraggyClimate climate)
    {
        var trailed = TrailRanges.Sample(x, z, climate);
        var craggy = CraggyRanges.Sample(x, z, climate);
        if (!trailed.Exists) return craggy;
        return !craggy.Exists || trailed.Hold > 0f || trailed.Apply(land) > craggy.Apply(land) ? trailed
            : craggy with { Hollow = false };
    }

    /// <summary>Whether snow slides off the steep face at (x, z) (<see cref="Features.SnowGenerator"/>).</summary>
    internal static bool ShedsSnow(float x, float z) => WildMassifs.ShedsSnow(x, z) || TrailRanges.ShedsSnow(x, z);

    /// <summary>0..1 how far the block clouds have thinned out over (x, z) toward rock that stands through them.</summary>
    internal static float CloudGap(float x, float z) => MathF.Max(TrailRanges.CloudGap(x, z), AlpineRegions.CloudGap(x, z));

    /// <summary>0..1 how far the high meadows' tint covers the grass at (x, z).</summary>
    internal static float MeadowTint(float x, float z) => MathF.Max(TrailRanges.MeadowTint(x, z), AlpineRegions.TintAt(x, z));

    /// <summary>Whether a trail runs through or right beside the box: nothing that stands on the ground may block one.</summary>
    internal static bool HasTrailIn(int minX, int minZ, int maxX, int maxZ)
    {
        // A box wider than the lookup reaches is walked in tiles
        const int tile = 16;
        const float around = 0.71f * tile + 1f;
        for (var x = minX; x <= maxX; x += tile)
        for (var z = minZ; z <= maxZ; z += tile)
        {
            var toX = Math.Min(x + tile - 1, maxX);
            var toZ = Math.Min(z + tile - 1, maxZ);
            var (midX, midZ) = (0.5f * (x + toX), 0.5f * (z + toZ));
            var distance = MathF.Min(around, 0.5f * MathF.Sqrt((toX - x) * (toX - x) + (toZ - z) * (toZ - z)) + 1f);
            if (TrailRanges.HasTrailNear(midX, midZ, distance) || AlpineRegions.HasTrailNear(midX, midZ, distance)) return true;
        }
        return false;
    }

    /// <summary>Whether a wild massif, a craggy or a trailed range or an alpine region stands within <paramref name="distance"/> of (x, z).</summary>
    internal static bool IsNear(float x, float z, float distance) =>
        WildMassifs.IsNear(x, z, distance) || IsRangeNear(x, z, distance);
}
