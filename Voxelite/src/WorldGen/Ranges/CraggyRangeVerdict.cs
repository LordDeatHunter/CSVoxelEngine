using System;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The verdict of one cell of the craggy ranges (<see cref="CraggyRanges"/>): the first of a few spots and headings whose
/// crest line lies on firm land clear of the spawn, the other ranges and the rock towers, with its body laid out from the
/// cell's hash. Reads the climate, those ranges' verdicts and the land without this term
/// (<see cref="TerrainGenerator.WildFreeLandHeight"/>), never a height it feeds.
/// </summary>
internal static class CraggyRangeVerdict
{
    internal static CraggyRangeSite? Build((int X, int Z) cell)
    {
        if (!CraggyRanges.Active) return null;
        const int cellBlocks = CraggyRangeConfig.CellBlocks;
        // No range of a cell wholly under the spawn clearing can keep clear of it
        if (!TerrainSites.TryRoll(cell.X, cell.Z, cellBlocks, CraggyRangeConfig.Salt, CraggyRangeConfig.Chance, 1f,
                out var hash, out _, out _, out _))
            return null;
        for (var t = 0; t < CraggyRangeConfig.SpotTries; t++)
            if (TryBuild(cell, SplitMix64.Mix(hash + (ulong)t * 0x9E3779B97F4A7C15UL)) is { } site)
                return site;
        return null;
    }

    private static CraggyRangeSite? TryBuild((int X, int Z) cell, ulong hash)
    {
        var x = (cell.X + SplitMix64.Unit(hash, 1)) * CraggyRangeConfig.CellBlocks;
        var z = (cell.Z + SplitMix64.Unit(hash, 2)) * CraggyRangeConfig.CellBlocks;
        var heading = SplitMix64.Unit(hash, 3) * MathF.PI;
        var halfLength = MathUtils.Lerp(CraggyRangeConfig.MinHalfLength, CraggyRangeConfig.MaxHalfLength,
            SplitMix64.Unit(hash, 4));
        var width = MathUtils.Lerp(CraggyRangeConfig.MinWidth, CraggyRangeConfig.MaxWidth, SplitMix64.Unit(hash, 5));
        var clear = CraggyRangeSite.ReachOf(halfLength, width) + WorldGenerationConfig.DynamicReliefSpawnClearStart;
        if (x * x + z * z < clear * clear) return null;

        const int knots = CraggyRangeSite.Knots;
        var height = MathUtils.Lerp(CraggyRangeConfig.MinHeight, CraggyRangeConfig.MaxHeight, SplitMix64.Unit(hash, 9));
        var crest = new float[knots];
        var ground = new float[knots];
        var site = new CraggyRangeSite(x, z, MathF.Cos(heading), MathF.Sin(heading), halfLength, width,
            CraggyRangeConfig.MaxBend * (2f * SplitMix64.Unit(hash, 6) - 1f), SplitMix64.Unit(hash, 7) * MathF.Tau,
            SplitMix64.Unit(hash, 8) * MathF.Tau, hash)
        {
            Crest = crest,
            Base = ground,
            Ledges = Ledges(hash, halfLength, height),
        };
        // How far the foot may lie from the crest line
        var body = width * (1f + CraggyRangeConfig.WidthVariation) + CraggyRangeConfig.WarpBlocks;
        var gaps = 0;
        for (var k = 0; k < knots; k++)
        {
            var (px, pz) = site.CrestPoint(site.KnotAlong(k));
            if (!HoldsRange(px, pz, body)) return null;
            // A river may cross a range through one gap, never run along its crest
            if (WaterBodies.RiverClearance(px, pz) < 0.6f && ++gaps > 1) return null;
            // Nor against an extreme range: its own foot sheds the scree there
            for (var side = -1; side <= 1; side += 2)
            {
                var (fx, fz) = site.CrestPoint(site.KnotAlong(k), side * 0.8f * width);
                if (ExtremeRanges.Profile(fx, fz, BiomeClassifier.PreIslandOceanWeight(fx, fz)) > 0f) return null;
            }
            ground[k] = Ground(site, k);
        }

        // The skyline: one main summit, the other knots anywhere between a saddle and nearly as high
        var main = (int)(SplitMix64.Unit(hash, 10) * knots);
        for (var k = 0; k < knots; k++)
        {
            var share = k == main ? 1f
                : MathUtils.Lerp(CraggyRangeConfig.SaddleShare, 0.97f, SplitMix64.Unit(hash, 11 + k));
            var room = WorldGenerationConfig.DynamicReliefCeilingHeight - CraggyRangeConfig.CeilingMargin - ground[k];
            crest[k] = MathF.Min(height * share, room);
            if (k == main && crest[k] < CraggyRangeConfig.MinClampedHeight) return null;
            if (crest[k] < CraggyRangeConfig.MinClampedHeight * CraggyRangeConfig.SaddleShare) return null;
        }
        return site;
    }

    // The mean land across the body at a knot, so the range stands on its own ground rather than on one hill of it
    internal static float Ground(CraggyRangeSite site, int k)
    {
        var (px, pz) = site.CrestPoint(site.KnotAlong(k));
        var (ax, az) = site.CrestPoint(site.KnotAlong(k), 0.6f * site.Width);
        var (bx, bz) = site.CrestPoint(site.KnotAlong(k), -0.6f * site.Width);
        return (TerrainGenerator.WildFreeLandHeight(px, pz) + TerrainGenerator.WildFreeLandHeight(ax, az)
                + TerrainGenerator.WildFreeLandHeight(bx, bz)) / 3f;
    }

    // Ledges evenly spread up the flank, each off its place by a share of the gap and slanting the other way from the one
    // under it, so they draw apart, meet and cross
    internal static CraggyLedge[] Ledges(ulong hash, float halfLength, float height)
    {
        var count = CraggyRangeConfig.MinLedges + (int)(SplitMix64.Unit(hash, 20)
            * (CraggyRangeConfig.MaxLedges - CraggyRangeConfig.MinLedges + 1));
        var ledges = new CraggyLedge[count];
        var top = CraggyRangeConfig.LedgeMaxShare * height;
        for (var k = 0; k < count; k++)
        {
            var share = (k + SplitMix64.Unit(hash, 21 + 4 * k)) / count;
            var grade = MathUtils.Lerp(CraggyRangeConfig.MinLedgeGrade, CraggyRangeConfig.MaxLedgeGrade,
                SplitMix64.Unit(hash, 22 + 4 * k));
            // A long range's paths climb gentler, so they stay on its flank from end to end
            grade *= MathF.Min(1f, 200f / halfLength);
            if (((k & 1) == 0) == (hash & 1) > 0) grade = -grade;
            ledges[k] = new CraggyLedge(MathUtils.Lerp(CraggyRangeConfig.LedgeMinRise + 5f, top, share), grade,
                MathUtils.Lerp(CraggyRangeConfig.LedgeMinWidth, CraggyRangeConfig.LedgeMaxWidth,
                    SplitMix64.Unit(hash, 23 + 4 * k)));
        }
        return ledges;
    }

    // Whether the crest line may cross (x, z): land off the sea, a desert, a wetland and the Charred province, its body
    // clear of the other ranges, of a rock tower and of every place a winding lake may lie
    internal static bool HoldsRange(float x, float z, float body)
    {
        var preOcean = BiomeClassifier.PreIslandOceanWeight(x, z);
        if (preOcean > 0f) return false;
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        if (ocean > 0f || desert > 0f || biome is Biome.Charred or Biome.Desert) return false;
        if (BiomeClassifier.WetlandWeight(x, z, ocean) > 0f) return false;
        if (BiomeClassifier.VolcanicProvince(x, z, ocean) > 0f) return false;
        if (ExtremeRanges.Profile(x, z, preOcean) > 0f) return false;
        return !WildMassifs.IsNear(x, z, body) && !RockTowers.IsNear(x, z, body + CraggyRangeConfig.TowerGap)
               && !WindingLakes.MayLieNear(x, z, body);
    }
}
