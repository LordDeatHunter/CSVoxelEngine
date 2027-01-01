using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Islands in the larger ponds of a Dynamic world. A pond whose size roll reaches
/// <see cref="BigWaterConfig.LakeIslandMinSize"/> grows one with <see cref="BigWaterConfig.LakeIslandChance"/>: a low,
/// ragged dome near the pond's middle, where the bowl is at full depth, so open water rings it. The island is expressed
/// as the pond's floor rising over its own surface (<see cref="Floor"/>), which the carve in
/// <see cref="TerrainGenerator.Compute"/> reads as a crest to raise the ground to (<see cref="CarveTarget"/>); the
/// column keeps the pond's water level, so it simply stands dry above it, and trees, grass and shore sand treat it as
/// the land it is. Every value is a pure function of the pond candidate and the column; outside an island the floor is
/// returned unchanged.
/// </summary>
internal static class LakeIslands
{
    /// <summary>The pond floor at (x, z), raised over <paramref name="surface"/> into an island's dome where the pond
    /// holds one. Returns <paramref name="floor"/> unchanged outside an island, for a pond too small to hold one, and in
    /// a Legacy world.</summary>
    internal static float FloorOf(PondCandidate pond, float x, float z, int surface, int floor)
    {
        if (!TryGetIsland(pond, out var islandX, out var islandZ, out var radius, out var crest)) return floor;
        var dx = x - islandX;
        var dz = z - islandZ;
        var d2 = dx * dx + dz * dz;
        var outer = radius * (1f + BigWaterConfig.LakeIslandShapeAmplitude);
        if (d2 >= outer * outer) return floor;

        var r = TerrainSites.Wobble(radius, BigWaterConfig.LakeIslandShapeAmplitude, TerrainNoise.LakeShapeNoise,
            x * 1.7f + 913f, z * 1.7f - 377f);
        if (d2 >= r * r) return floor;
        var dome = MathUtils.SmoothStep(1f - MathF.Sqrt(d2) / r);
        return MathUtils.Lerp(floor, surface + crest, dome);
    }

    /// <summary><see cref="FloorOf"/> rounded to the integer floor the pond tier reports.</summary>
    internal static int Floor(PondCandidate pond, float x, float z, int surface, int floor) =>
        (int)MathF.Round(FloorOf(pond, x, z, surface, floor));

    /// <summary>
    /// The height a lake carve pulls a column toward: a floor at or under the surface only ever digs (never filling
    /// ground the lake already sits below, so on a slope the bowl only lowers), while a floor over the surface is an
    /// island's crest, which the column is raised or lowered to so the island stands clear of the water.
    /// </summary>
    internal static float CarveTarget(int floor, int surface, float height) =>
        floor > surface ? floor : MathF.Min(floor, height);

    /// <summary>Whether the pond holds an island, and its center, radius and crest height over the water.</summary>
    internal static bool TryGetIsland(PondCandidate pond, out float x, out float z, out float radius, out int crest)
    {
        x = z = radius = 0f;
        crest = 0;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || pond.Size < BigWaterConfig.LakeIslandMinSize) return false;
        // A steep tarn fills only the low side of its bowl, so an island there would stand on dry ground
        if (pond.Steep) return false;
        if (SplitMix64.Unit(pond.Hash, 8) >= BigWaterConfig.LakeIslandChance) return false;

        var angle = SplitMix64.Unit(pond.Hash, 9) * MathF.Tau;
        var offset = pond.Nominal * BigWaterConfig.LakeIslandOffsetShare * SplitMix64.Unit(pond.Hash, 10);
        x = pond.CenterX + MathF.Cos(angle) * offset;
        z = pond.CenterZ + MathF.Sin(angle) * offset;
        radius = pond.Nominal * MathUtils.Lerp(BigWaterConfig.LakeIslandMinShare, BigWaterConfig.LakeIslandMaxShare,
            SplitMix64.Unit(pond.Hash, 11));
        crest = BigWaterConfig.LakeIslandMinCrest + (int)(SplitMix64.Unit(pond.Hash, 12)
            * (BigWaterConfig.LakeIslandMaxCrest - BigWaterConfig.LakeIslandMinCrest + 1));
        return true;
    }
}
