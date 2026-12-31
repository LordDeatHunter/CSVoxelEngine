using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Alps;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The verdicts of one cell of a class of trailed ranges (<see cref="TrailRangeLattice"/>), in two steps so that two
/// neighbors can settle who stands without asking each other in a circle: <see cref="Body"/> finds a spot that holds the
/// body, reading the climate and the older land forms' verdicts and never a height it feeds; <see cref="Build"/> drops it
/// where a neighbor's body comes first, and lays its trails.
/// </summary>
internal static class TrailRangeVerdict
{
    internal static CraggyRangeSite? Body(TrailRangeTier tier, (int X, int Z) cell)
    {
        if (!TrailRanges.Active || !TerrainSites.TryRoll(cell.X, cell.Z, tier.CellBlocks, tier.Salt,
                tier.Chance, 1f, out var hash, out _, out _, out _)) return null;
        for (var t = 0; t < TrailRangeConfig.SpotTries; t++)
            if (TryBody(tier, cell, SplitMix64.Mix(hash + (ulong)t * 0x9E3779B97F4A7C15UL),
                    crowds: tier.Great && t >= TrailRangeConfig.FreeSpotTries) is { } body) return body;
        return null;
    }

    // The body one hash lays out, where the land holds it; one that crowds may take a craggy range's place
    private static CraggyRangeSite? TryBody(TrailRangeTier tier, (int X, int Z) cell, ulong hash, bool crowds)
    {
        var x = (cell.X + SplitMix64.Unit(hash, 1)) * tier.CellBlocks;
        var z = (cell.Z + SplitMix64.Unit(hash, 2)) * tier.CellBlocks;
        var heading = SplitMix64.Unit(hash, 3) * MathF.PI;
        var halfLength = Between(tier.HalfLength, SplitMix64.Unit(hash, 4));
        var width = Between(tier.Width, SplitMix64.Unit(hash, 5));
        var clear = CraggyRangeSite.ReachOf(halfLength, width) + tier.MaxBend + WorldGenerationConfig.DynamicReliefSpawnClearStart;
        if (x * x + z * z < clear * clear) return null;

        const int knots = CraggyRangeSite.Knots;
        var height = Between(tier.Height, SplitMix64.Unit(hash, 9));
        var (crest, ground) = (new float[knots], new float[knots]);
        var site = new CraggyRangeSite(x, z, MathF.Cos(heading), MathF.Sin(heading), halfLength, width,
            tier.MaxBend * (2f * SplitMix64.Unit(hash, 6) - 1f), SplitMix64.Unit(hash, 7) * MathF.Tau,
            SplitMix64.Unit(hash, 8) * MathF.Tau, hash)
        {
            Crest = crest,
            Base = ground,
            Ledges = CraggyRangeVerdict.Ledges(hash, halfLength, height),
            ExtraReach = tier.MaxBend,
        };
        // How far the foot may lie from the crest line
        var body = width * (1f + CraggyRangeConfig.WidthVariation) + CraggyRangeConfig.WarpBlocks;
        for (var k = 0; k < knots; k++)
            if (!HoldsKnot(tier, site, site.KnotAlong(k), body, crowds)) return null;

        Span<float> skyline = stackalloc float[knots];
        Skyline(hash, skyline);
        for (var k = 0; k < knots; k++)
        {
            ground[k] = CraggyRangeVerdict.Ground(site, k);
            var room = tier.Ceiling - TrailRangeConfig.CeilingMargin - ground[k];
            crest[k] = MathF.Min(height * skyline[k], room);
            if (skyline[k] >= 1f && crest[k] < tier.MinClampedHeight) return null;
            if (crest[k] < tier.MinClampedHeight * 0.4f) return null;
        }
        return site;
    }

    private static float Between((float Min, float Max) range, float share) => MathUtils.Lerp(range.Min, range.Max, share);

    private static bool HoldsKnot(TrailRangeTier tier, CraggyRangeSite site, float along, float body, bool crowds)
    {
        var (px, pz) = site.CrestPoint(along);
        if (!CraggyRangeVerdict.HoldsRange(px, pz, body)) return false;
        if (WaterBodies.RiverClearance(px, pz) < 0.6f) return false;
        for (var side = -1; side <= 1; side += 2)
        {
            var (fx, fz) = site.CrestPoint(along, side * 0.8f * site.Width);
            if (ExtremeRanges.Profile(fx, fz, BiomeClassifier.PreIslandOceanWeight(fx, fz)) > 0f) return false;
        }
        // Feet may meet, bodies not: a great range looks for ground the craggy ones leave free and takes the place of one
        // when there is none, and a mid range keeps off both
        var gap = TrailRangeConfig.CraggyGapShare * site.Width;
        return tier.Great ? crowds || !CraggyRanges.IsSpotNear(px, pz, gap)
            : !CraggyRanges.IsNear(px, pz, gap) && !TrailRanges.Great.IsNear(px, pz, body);
    }

    // Each knot's share of the main summit's rise: a long even ridge, one horn between falling shoulders, twin summits over
    // a deep saddle, or a flank that climbs in steps to a head at one end
    private static void Skyline(ulong hash, Span<float> shares)
    {
        var last = shares.Length - 1;
        var kind = (int)(SplitMix64.Unit(hash, 40) * 4f);
        var main = 1 + (int)(SplitMix64.Unit(hash, 10) * (last - 1));
        var turned = SplitMix64.Unit(hash, 41) < 0.5f;
        for (var k = 0; k <= last; k++)
        {
            var roll = SplitMix64.Unit(hash, 11 + k);
            var from = turned ? last - k : k;
            shares[k] = kind switch
            {
                0 => k == main ? 1f : MathUtils.Lerp(0.74f, 0.97f, roll),
                1 => MathF.Max(0.44f, 1f - 0.19f * Math.Abs(k - main) - (k == main ? 0f : 0.12f * roll)),
                2 => from switch
                {
                    1 => 1f,
                    4 => MathUtils.Lerp(0.88f, 0.98f, roll),
                    0 or 5 => MathUtils.Lerp(0.5f, 0.7f, roll),
                    _ => MathUtils.Lerp(0.56f, 0.72f, roll),
                },
                _ => from == last - 1 ? 1f : from == last ? MathUtils.Lerp(0.7f, 0.85f, roll)
                    : MathUtils.Lerp(0.42f, 0.86f, (from + 0.6f * roll) / (last - 1)),
            };
        }
    }

    /// <summary>The range of a cell whose <see cref="Body"/> found a spot, or null.</summary>
    internal static TrailRangeSite? Build(TrailRangeLattice lattice, (int X, int Z) cell)
    {
        if (lattice.BodyAt(cell.X, cell.Z) is not { } body) return null;
        for (var dx = -2; dx <= 2; dx++)
        for (var dz = -2; dz <= 2; dz++)
            if ((dx != 0 || dz != 0) && lattice.BodyAt(cell.X + dx, cell.Z + dz) is { } other && other.Hash < body.Hash
                && Meet(body, other)) return null;

        var tops = 0f;
        var highest = 0f;
        for (var k = 0; k < CraggyRangeSite.Knots; k++)
        {
            if (body.Crest[k] <= highest) continue;
            highest = body.Crest[k];
            tops = body.Base[k];
        }
        // A range stands by the trail up its own body, so a meadow, which reshapes one side, never adds or drops a range
        if (Trail(body, tops, highest) is not { } trail) return null;
        if (lattice.Tier.Great && MeadowSide(body) is var side and not 0)
        {
            var green = body.WithMeadow(side);
            if (Trail(green, tops, highest) is { } climb) (body, trail) = (green, climb);
        }
        return new TrailRangeSite(lattice.Tier, body, 700f + 90f * SplitMix64.Unit(body.Hash, 42), [trail]);
    }

    private static RangeTrail? Trail(CraggyRangeSite body, float tops, float highest)
    {
        var face = new CraggyTrailFace(body);
        for (var t = 0; t < TrailRangeConfig.TrailTries; t++)
            if (TrailTracer.Trace(face, SplitMix64.Mix(body.Hash + 1000 + (ulong)t), tops + TrailRangeConfig.GoalShare * highest) is { } trail
                && trail.Nodes[^1].Y - trail.Nodes[0].Y >= TrailRangeConfig.LeastClimbShare * highest) return trail;
        return null;
    }

    // The side of a great range that carries a high meadow, or 0: some of them, and only where grass grows along most of it
    // and no desert, burnt or frozen land on the rest
    private static int MeadowSide(CraggyRangeSite body)
    {
        if (AlpineConfig.MeadowsEnabled <= 0f || SplitMix64.Unit(body.Hash, 50) >= AlpineConfig.MeadowChance) return 0;
        var green = 0;
        for (var k = 0; k < CraggyRangeSite.Knots; k++)
        {
            var (x, z) = body.CrestPoint(body.KnotAlong(k));
            var biome = TerrainGenerator.BiomeAt(x, z);
            if (!BiomeTraits.GrassFilled(biome)) return 0;
            if (AlpineRegions.GrowsMeadows(biome)) green++;
        }
        if (green < AlpineConfig.MeadowKnots) return 0;
        return SplitMix64.Unit(body.Hash, 51) < 0.5f ? -1 : 1;
    }

    // Whether two bodies of a class would run into each other
    private static bool Meet(CraggyRangeSite a, CraggyRangeSite b)
    {
        var apart = a.Reach + b.Reach;
        var (dx, dz) = (a.X - b.X, a.Z - b.Z);
        if (dx * dx + dz * dz >= apart * apart) return false;
        var gap = (a.Width + b.Width) * (1f + CraggyRangeConfig.WidthVariation);
        const int points = 2 * CraggyRangeSite.Knots;
        for (var i = 0; i <= points; i++)
        for (var j = 0; j <= points; j++)
        {
            var (ax, az) = a.CrestPoint(a.HalfLength * (2f * i / points - 1f));
            var (bx, bz) = b.CrestPoint(b.HalfLength * (2f * j / points - 1f));
            if ((ax - bx) * (ax - bx) + (az - bz) * (az - bz) < gap * gap) return true;
        }
        return false;
    }
}
