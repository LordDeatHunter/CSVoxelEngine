using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// Picks a chamber's themes. Its lead theme is drawn from its own candidate's hash (salt <see cref="LeadSalt"/>) by the
/// weights its cave biome favors (<see cref="BiomeOf"/>: crystal spires and shards, fungal tables and terraces, the
/// magma deep arches, broken pillars, bridges and basalt columns, frozen curtains, desert stacks and breakdown), and it
/// never repeats the lead any fitting neighbor cell would draw first, so two rooms side by side lead differently; the
/// neighbors' leads keep only <see cref="ChamberFormConfig.NeighborThemeWeight"/> of their weight for the rest. The rest
/// come from the layout's stream without repeats: one more from <see cref="ChamberFormConfig.SecondThemeRadius"/>, two
/// from <see cref="ChamberFormConfig.ThirdThemeRadius"/>, three from <see cref="ChamberFormConfig.FourthThemeRadius"/>.
/// A room from <see cref="ChamberFormConfig.AlwaysPillarRadius"/> always holds pillars. A sinkhole is placed first.
/// </summary>
internal static class ChamberThemes
{
    internal const ulong LeadSalt = 0x6C05UL;

    private static readonly int ThemeCount = Enum.GetValues<ChamberTheme>().Length;

    /// <summary>The themes of the chamber of <paramref name="cell"/>, grown from candidate <paramref name="c"/>.</summary>
    internal static ChamberTheme[] Pick((int X, int Y, int Z) cell, in ChamberCandidate c, SplitMix64 rng)
    {
        var count = c.Radius >= ChamberFormConfig.FourthThemeRadius ? 4
            : c.Radius >= ChamberFormConfig.ThirdThemeRadius ? 3
            : c.Radius >= ChamberFormConfig.SecondThemeRadius ? 2 : 1;
        var weights = Weights(BiomeOf(c));
        Span<bool> neighbors = stackalloc bool[ThemeCount];
        foreach (var n in ChamberSites.Neighbors(cell))
        {
            // The roll first: a lead counted already is not worth reading the ground over another neighbor for
            var other = ChamberSites.Roll(n);
            if (!other.Fits) continue;
            ref var counted = ref neighbors[(int)RawLead(other)];
            counted = counted || ChamberSites.CandidateAt(n).Fits;
        }

        var picked = new List<ChamberTheme>(count + 1) { Lead(c, weights, neighbors) };
        for (var t = 0; t < ThemeCount; t++)
            if (neighbors[t]) weights[t] *= ChamberFormConfig.NeighborThemeWeight;
        while (picked.Count < count) picked.Add(Draw(weights, picked, rng.NextFloat()));
        if (c.Radius >= ChamberFormConfig.AlwaysPillarRadius
            && !picked.Contains(ChamberTheme.PillarHall) && !picked.Contains(ChamberTheme.BrokenPillars))
            picked.Add(c.FloorY < ChamberFormConfig.BrokenHallBelowY && rng.NextFloat() < 0.5f
                ? ChamberTheme.BrokenPillars : ChamberTheme.PillarHall);
        // The drop is dug first, so every form after it keeps clear of the hole
        var sink = picked.IndexOf(ChamberTheme.Sinkhole);
        if (sink > 0) (picked[0], picked[sink]) = (picked[sink], picked[0]);
        // Then the pillars, which need the most floor: the smaller forms fill in round them
        var pillars = picked.FindIndex(t => t is ChamberTheme.PillarHall or ChamberTheme.BrokenPillars);
        var first = sink >= 0 ? 1 : 0;
        if (pillars > first) (picked[first], picked[pillars]) = (picked[pillars], picked[first]);
        return picked.ToArray();
    }

    /// <summary>The cave biome whose taste a chamber follows: the sub-band's, else the echo of the surface over it.</summary>
    internal static CaveBiome BiomeOf(in ChamberCandidate c)
    {
        var sub = CaveBiomes.SubBandAt((int)c.X, (int)c.FloorY + 2, (int)c.Z);
        if (sub != CaveBiome.Plain || c.FloorY < WorldGenerationConfig.CaveEchoBottomY - WorldGenerationConfig.CaveEchoDriftBlocks)
            return sub;
        return CaveBiomes.EchoOf(TerrainGenerator.BiomeAt(c.X, c.Z));
    }

    // The lead the candidate draws before it looks at its neighbors
    private static ChamberTheme RawLead(in ChamberCandidate c)
    {
        var weights = Weights(BiomeOf(c));
        return Draw(weights, [], SplitMix64.Unit(c.Hash ^ LeadSalt, 0));
    }

    // The raw lead, or a fresh draw past every lead a neighbor draws when it would repeat one
    private static ChamberTheme Lead(in ChamberCandidate c, float[] weights, ReadOnlySpan<bool> neighbors)
    {
        var raw = Draw(weights, [], SplitMix64.Unit(c.Hash ^ LeadSalt, 0));
        if (!neighbors[(int)raw]) return raw;
        var free = (float[])weights.Clone();
        var any = false;
        for (var t = 0; t < ThemeCount; t++)
        {
            if (neighbors[t]) free[t] = 0f;
            any |= free[t] > 0f;
        }
        return any ? Draw(free, [], SplitMix64.Unit(c.Hash ^ LeadSalt, 1)) : raw;
    }

    // A weighted draw by roll in 0..1 over the themes not yet taken
    private static ChamberTheme Draw(float[] weights, List<ChamberTheme> taken, float roll)
    {
        var total = 0f;
        for (var t = 0; t < ThemeCount; t++)
            if (!taken.Contains((ChamberTheme)t)) total += weights[t];
        roll *= total;
        var last = ChamberTheme.PillarHall;
        for (var t = 0; t < ThemeCount; t++)
        {
            if (taken.Contains((ChamberTheme)t) || weights[t] <= 0f) continue;
            last = (ChamberTheme)t;
            roll -= weights[t];
            if (roll <= 0f) break;
        }
        return last;
    }

    // The theme weights a cave biome favors, in ChamberTheme order
    private static float[] Weights(CaveBiome biome) => biome switch
    {
        //                         Pill Brok Arch Brid Tabl Hill Spir Terr Curt Sink Shel Stac Orga Brea Pend Shar
        CaveBiome.Crystal => [1.6f, 0.5f, 0.6f, 0.6f, 0.4f, 0.5f, 4.0f, 0.5f, 1.2f, 0.7f, 0.6f, 0.4f, 0.6f, 0.5f, 1.4f, 5.0f],
        CaveBiome.Fungal => [1.0f, 0.4f, 0.6f, 0.5f, 4.5f, 2.0f, 0.6f, 3.5f, 0.8f, 0.6f, 1.2f, 0.8f, 0.4f, 0.6f, 1.6f, 0.3f],
        CaveBiome.MagmaDeep => [0.8f, 3.5f, 3.0f, 3.0f, 0.5f, 0.6f, 0.8f, 0.4f, 0.4f, 1.6f, 0.8f, 0.8f, 3.2f, 1.6f, 0.8f, 0.4f],
        CaveBiome.FrozenEcho => [1.5f, 0.6f, 0.8f, 0.8f, 0.6f, 0.8f, 2.2f, 1.0f, 5.0f, 0.8f, 1.0f, 0.6f, 0.5f, 0.8f, 1.6f, 1.0f],
        CaveBiome.DesertEcho => [1.0f, 1.0f, 1.6f, 0.8f, 2.2f, 1.6f, 0.6f, 0.8f, 0.4f, 1.0f, 1.0f, 5.0f, 0.5f, 3.2f, 0.6f, 0.3f],
        _ => [2.0f, 1.0f, 1.2f, 1.0f, 1.2f, 1.2f, 1.4f, 1.0f, 1.2f, 0.9f, 1.0f, 1.1f, 0.8f, 1.1f, 1.1f, 0.6f],
    };
}
