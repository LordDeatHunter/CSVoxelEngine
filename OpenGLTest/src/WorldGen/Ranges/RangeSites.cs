namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The hashed mountains as one: the gate that keeps another land form, a landmark or a lake off the rare
/// <see cref="WildMassifs"/>, the common <see cref="CraggyRanges"/> and the <see cref="TrailRanges"/>, and the craggy and
/// trailed ranges' share of the height term. The gates answer from verdicts that never read a height with their own term in
/// it, so a height term's or a lake's verdict may ask.
/// </summary>
internal static class RangeSites
{
    /// <summary>Whether a craggy or a trailed range stands within <paramref name="distance"/> of (x, z).</summary>
    internal static bool IsRangeNear(float x, float z, float distance) =>
        CraggyRanges.IsNear(x, z, distance) || TrailRanges.IsNear(x, z, distance);

    /// <summary>The craggy or trailed range's effect on column (x, z), whose land without them is
    /// <paramref name="land"/>: the one's that lifts it higher where their feet meet, but a trail always keeps its floor.</summary>
    internal static CraggyColumn Sample(float x, float z, float land, in CraggyClimate climate)
    {
        var trailed = TrailRanges.Sample(x, z, climate);
        var craggy = CraggyRanges.Sample(x, z, climate);
        if (!trailed.Exists) return craggy;
        return !craggy.Exists || trailed.Hold > 0f || trailed.Apply(land) > craggy.Apply(land) ? trailed
            : craggy with { Hollow = false };
    }

    /// <summary>Whether snow slides off the steep face at (x, z) (<see cref="Features.SnowGenerator"/>).</summary>
    internal static bool ShedsSnow(float x, float z) => WildMassifs.ShedsSnow(x, z) || TrailRanges.ShedsSnow(x, z);

    /// <summary>Whether a wild massif, a craggy or a trailed range stands within <paramref name="distance"/> of (x, z).</summary>
    internal static bool IsNear(float x, float z, float distance) =>
        WildMassifs.IsNear(x, z, distance) || IsRangeNear(x, z, distance);
}
