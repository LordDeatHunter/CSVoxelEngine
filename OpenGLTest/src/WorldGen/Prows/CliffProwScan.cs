using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Prows;

/// <summary>
/// Finds the wall a cell's cliff prow grows from. The cell's land is read on a coarse grid; every point that could be the
/// edge of a wall is scored by how deep and how steeply the land falls away in front of it, how open the land lies round a prow
/// standing there and how evenly it runs on behind,
/// the best few are moved onto the true edge, and the first a prow fits on (<see cref="Fits"/>) with nothing else in its way
/// (<see cref="CliffProwSites.IsClear"/>) is kept, shortened where a rolled reach finds too little room.
/// </summary>
internal static class CliffProwScan
{
    private readonly record struct Edge(float X, float Z, float Angle, float Score);

    // The land on the cell's grid and a margin round it, each point read when first asked
    private readonly struct Grid(int originX, int originZ, int size)
    {
        private readonly float[] _heights = CreateUnread(size * size);

        private static float[] CreateUnread(int count)
        {
            var heights = new float[count];
            Array.Fill(heights, float.NaN);
            return heights;
        }

        internal float this[int i, int j]
        {
            get
            {
                ref var height = ref _heights[i * size + j];
                if (float.IsNaN(height))
                    height = TerrainGenerator.LandHeightAt(originX + i * CliffProwConfig.GridStep, originZ + j * CliffProwConfig.GridStep);
                return height;
            }
        }

        internal float At(float x, float z)
        {
            var fx = Math.Clamp((x - originX) / CliffProwConfig.GridStep, 0f, size - 1.001f);
            var fz = Math.Clamp((z - originZ) / CliffProwConfig.GridStep, 0f, size - 1.001f);
            var (i, j) = ((int)fx, (int)fz);
            return MathUtils.Lerp(MathUtils.Lerp(this[i, j], this[i, j + 1], fz - j),
                MathUtils.Lerp(this[i + 1, j], this[i + 1, j + 1], fz - j), fx - i);
        }
    }

    // Room for the open land past the tip of a prow at the cell's edge
    private const int Pad = 8;

    /// <summary>The uncached verdict of a cell, or null where no wall in it carries a prow.</summary>
    internal static CliffProw? Find(int gx, int gz)
    {
        var hash = SplitMix64.Hash(gx, gz, WorldGenerationConfig.Seed ^ CliffProwConfig.Salt);
        if (SplitMix64.Unit(hash, 0) >= CliffProwConfig.Chance) return null;
        const int step = CliffProwConfig.GridStep;
        const int inner = (CliffProwConfig.CellBlocks - 2 * CliffProwConfig.CellMargin) / step + 1;
        const int size = inner + 2 * Pad;
        var grid = new Grid(gx * CliffProwConfig.CellBlocks + CliffProwConfig.CellMargin - Pad * step,
            gz * CliffProwConfig.CellBlocks + CliffProwConfig.CellMargin - Pad * step, size);
        var (low, high) = (float.MaxValue, float.MinValue);
        for (var i = 0; i < size; i += CliffProwConfig.CoarseSteps)
        for (var j = 0; j < size; j += CliffProwConfig.CoarseSteps)
        {
            low = MathF.Min(low, grid[i, j]);
            high = MathF.Max(high, grid[i, j]);
        }
        if (high - low < CliffProwConfig.MinDrop || high < WorldGenerationConfig.SeaLevel + CliffProwConfig.MinRootAboveSea)
            return null;

        var edges = new List<Edge>();
        for (var i = Pad; i < Pad + inner; i++)
        for (var j = Pad; j < Pad + inner; j++)
            if (BestEdge(grid, gx, gz, i, j) is { } edge) edges.Add(edge);
        edges.Sort(static (a, b) => b.Score != a.Score ? b.Score.CompareTo(a.Score)
            : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));

        var tries = 0;
        for (var k = 0; k < edges.Count && tries < CliffProwConfig.EdgeTries; k++)
        {
            var (x, z) = OntoEdge(edges[k]);
            // Most of a wall's points are bare rock, which one look tells
            if (!HasTurf(x, z, edges[k].Angle)) continue;
            tries++;
            var roll = SplitMix64.Mix(hash + (ulong)k + 1UL);
            for (var reach = Roll(roll, 0, CliffProwConfig.MinReach, CliffProwConfig.MaxReach);
                 reach >= CliffProwConfig.MinReach; reach *= CliffProwConfig.ShrinkStep)
            {
                if (Build(x, z, edges[k].Angle, reach, roll) is not { } prow || !Fits(prow)) continue;
                if (CliffProwSites.IsClear(prow)) return Dressed(prow);
                break;
            }
        }
        return null;
    }

    // The heading the land falls away best in from grid point (i, j), or null where it is no wall's edge
    private static Edge? BestEdge(in Grid grid, int gx, int gz, int i, int j)
    {
        var x = gx * CliffProwConfig.CellBlocks + CliffProwConfig.CellMargin + (i - Pad) * CliffProwConfig.GridStep;
        var z = gz * CliffProwConfig.CellBlocks + CliffProwConfig.CellMargin + (j - Pad) * CliffProwConfig.GridStep;
        if ((long)x * x + (long)z * z < (long)CliffProwConfig.SpawnClearRadius * CliffProwConfig.SpawnClearRadius) return null;
        var here = grid[i, j];
        if (here < WorldGenerationConfig.SeaLevel + CliffProwConfig.MinRootAboveSea
            || here > CraggyRangeConfig.GreenTopHeight) return null;
        Edge? best = null;
        for (var k = 0; k < CliffProwConfig.Headings; k++)
        {
            var angle = k * MathF.Tau / CliffProwConfig.Headings;
            var (sin, cos) = MathF.SinCos(angle);
            var near = here - grid.At(x + 16f * cos, z + 16f * sin);
            var mid = here - grid.At(x + 32f * cos, z + 32f * sin);
            if (near < 6f || mid < CliffProwConfig.MinDrop * 0.6f) continue;
            var far = here - grid.At(x + 60f * cos, z + 60f * sin);
            if (far < CliffProwConfig.MinDrop) continue;
            var behind = MathF.Abs(grid.At(x - 12f * cos, z - 12f * sin) - here)
                         + 0.5f * MathF.Abs(grid.At(x - 26f * cos, z - 26f * sin) - here);
            var open = CoarseOpenDrop(grid, x, z, sin, cos, here);
            if (open < CliffProwConfig.CoarseOpenShare * CliffProwConfig.MinOpenDrop) continue;
            var score = near + mid + 0.5f * far - 1.6f * behind
                        + CliffProwConfig.OpenScore * MathF.Min(open, CliffProwConfig.MaxOpenScored);
            if (here - far < WorldGenerationConfig.SeaLevel
                || TerrainGenerator.SurfaceWaterWeight(x + 50f * cos, z + 50f * sin) > WorldGenerationConfig.WaterBodyThreshold)
                score += CliffProwConfig.WaterScore;
            if (best is not { } b || score > b.Score) best = new Edge(x, z, angle, score);
        }
        return best;
    }

    // The least drop from an edge to the land round the outer half of a middling prow there, read off the grid
    private static float CoarseOpenDrop(in Grid grid, float x, float z, float sin, float cos, float top)
    {
        const float reach = CliffProwConfig.CoarseReach;
        const float wide = CliffProwConfig.OpenBlocks;
        var least = float.MaxValue;
        foreach (var (along, across) in (ReadOnlySpan<(float, float)>)
                 [
                     (CliffProwConfig.OpenFrom * reach, wide), (CliffProwConfig.OpenFrom * reach, 0.6f * wide),
                     (reach, wide), (reach, 0.5f * wide), (reach + 0.7f * wide, 0.7f * wide), (reach + wide, 0f)
                 ])
        foreach (var side in (ReadOnlySpan<float>)[-across, across])
            least = MathF.Min(least, DropTo(top, grid.At(x + along * cos - side * sin, z + along * sin + side * cos)));
        return least;
    }

    // The point along the edge's heading, near its grid point, where even land breaks off into the wall
    private static (float X, float Z) OntoEdge(Edge edge)
    {
        var (sin, cos) = MathF.SinCos(edge.Angle);
        var (best, bestBreak) = (0f, float.MinValue);
        for (var along = -12f; along <= 12f; along += 3f)
        {
            float Land(float at) => TerrainGenerator.LandHeightAt(edge.X + at * cos, edge.Z + at * sin);
            var here = Land(along);
            var edgeBreak = here - Land(along + 9f) - 1.5f * MathF.Abs(here - Land(along - 9f));
            if (edgeBreak <= bestBreak) continue;
            (best, bestBreak) = (along, edgeBreak);
        }
        return (edge.X + best * cos, edge.Z + best * sin);
    }

    // The prow rolled for an edge at one reach, its foot measured on the land in front; null over too low a wall
    private static CliffProw? Build(float x, float z, float angle, float reach, ulong roll)
    {
        var top = TerrainGenerator.LandHeight(x, z, out CraggyColumn range);
        var (sin, cos) = MathF.SinCos(angle);
        var foot = top - TerrainGenerator.LandHeightAt(x + 0.36f * reach * cos, z + 0.36f * reach * sin);
        if (foot is < CliffProwConfig.MinFootDepth or > CliffProwConfig.MaxFootDepth) return null;
        return new CliffProw(new CliffProwShape(x, z, angle, top, reach,
            MathF.Min(reach * Roll(roll, 1, CliffProwConfig.MinRootShare, CliffProwConfig.MaxRootShare),
                CliffProwConfig.MaxRootHalfWidth),
            Roll(roll, 2, CliffProwConfig.MinTipHalfWidth, CliffProwConfig.MaxTipHalfWidth),
            Roll(roll, 3, CliffProwConfig.MinRise, CliffProwConfig.MaxRise),
            Roll(roll, 4, -CliffProwConfig.MaxBend, CliffProwConfig.MaxBend), foot,
            Roll(roll, 5, CliffProwConfig.MinTipThickness, CliffProwConfig.MaxTipThickness),
            Roll(roll, 6, CliffProwConfig.MinSweep, CliffProwConfig.MaxSweep), range.Fade >= 1f, Biome.Forest, false));
    }

    // The prow with the land it grows from read off the ground there
    private static CliffProw Dressed(CliffProw prow)
    {
        var land = LandBehind(prow);
        var layered = !prow.Shape.OnRange && TerrainStrata.IsArid(land) && GrowsFromBareWall(prow);
        return new CliffProw(prow.Shape with { Land = land, Layered = layered });
    }

    // Whether most of the wall on both sides of the root is bare rock
    private static bool GrowsFromBareWall(CliffProw prow)
    {
        var probe = new WaterfallProbe();
        var bare = 0;
        for (var along = 0f; along <= 12f; along += 4f)
        foreach (var off in (ReadOnlySpan<float>)[5f, 11f, 17f])
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var (x, z) = prow.At(along, side * (prow.HalfWidthAt(along) + off));
            bare += probe.IsBare((int)MathF.Floor(x), (int)MathF.Floor(z)) ? 1 : -1;
        }
        return bare > 0;
    }

    // The biome most of the land behind the root is, a shore counted as the land it belongs to
    private static Biome LandBehind(CliffProw prow)
    {
        Span<int> counts = stackalloc int[Enum.GetValues<Biome>().Length];
        var most = 0;
        foreach (var along in (ReadOnlySpan<float>)[-4f, -10f, -17f, -24f])
        foreach (var share in (ReadOnlySpan<float>)[0f, -0.6f, 0.6f])
        {
            var (x, z) = prow.At(along, share * prow.Shape.RootHalfWidth);
            var biome = TerrainGenerator.BiomeAt(x, z);
            if (biome is Biome.Ocean or Biome.Beach) biome = CoastShores.LandBiomeAt(x, z);
            if (++counts[(int)biome] > counts[most] || most == (int)biome) most = (int)biome;
        }
        return (Biome)most;
    }

    // Whether the land behind an edge wears turf, on ordinary land or on a range
    private static bool HasTurf(float x, float z, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        (x, z) = (x - 5f * cos, z - 5f * sin);
        var land = TerrainGenerator.LandHeight(x, z, out CraggyColumn range);
        return (range.Fade >= 1f
                   ? range.Surface == CraggySurface.Green && land <= CraggyRangeConfig.GreenTopHeight - CliffProwConfig.RangeTopMargin
                   : land <= WorldGenerationConfig.DynamicMountainRockHeight - CliffProwConfig.RockLineMargin)
               && HoldsRoot(TerrainGenerator.BiomeAt(x, z));
    }

    /// <summary>
    /// Whether the land carries the prow: land that runs on level behind its root, a real drop beside and under it, open land
    /// all round its outer half, no climate whose ground could not lie on it, and no path under its rock.
    /// </summary>
    internal static bool Fits(CliffProw prow)
    {
        var shape = prow.Shape;
        // The land behind it at its own level
        foreach (var across in (ReadOnlySpan<float>)[-0.55f, 0f, 0.55f])
        {
            var over = Land(prow, -5f, across * shape.RootHalfWidth) - shape.Top;
            if (over < -CliffProwConfig.MaxLandUnderRoot || over > CliffProwConfig.MaxLandOverRoot) return false;
        }
        // Standing proud of the land close beside it and far beyond the tip
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            if (shape.Top - Land(prow, 0.4f * shape.Reach, side * (prow.HalfWidthAt(0.4f * shape.Reach) + 8f))
                < CliffProwConfig.MinProudBeside) return false;
        if (shape.Top - Land(prow, 2.2f * shape.Reach, 0f) < CliffProwConfig.MinProudFarOff || !StandsInTheOpen(prow)) return false;
        // The rock at the root is whole: no ravine, canyon, lake or river cuts it
        foreach (var along in (ReadOnlySpan<float>)[-8f, 2f, 0.2f * shape.Reach])
        {
            var (x, z) = prow.At(along, 0f);
            if (TerrainGenerator.SurfaceWaterWeight(x, z) > 0f || TerrainGenerator.CutDepthAt(x, z) > 0) return false;
        }
        return HasRoom(prow) && KeepsPaths(prow);
    }

    // All land round the outer half, on both sides and in a fan past the tip, well under the top (see MinOpenDrop)
    private static bool StandsInTheOpen(CliffProw prow)
    {
        var shape = prow.Shape;
        // From the far end in: a neighboring wall shows there first
        for (var off = CliffProwConfig.OpenBlocks; off > 0; off -= CliffProwConfig.OpenStep)
        {
            foreach (var share in (ReadOnlySpan<float>)[0f, 0.35f, 0.7f, 1f])
            {
                var along = MathUtils.Lerp(CliffProwConfig.OpenFrom, 1f, share) * shape.Reach;
                var across = MathF.Max(prow.HalfWidthAt(along), shape.TipHalfWidth) + off;
                if (!IsUnder(-across) || !IsUnder(across)) return false;

                bool IsUnder(float side) => DropTo(shape.Top, Land(prow, along, side)) >= CliffProwConfig.MinOpenDrop;
            }
            foreach (var turn in (ReadOnlySpan<float>)[-0.9f, -0.4f, 0f, 0.4f, 0.9f])
                if (DropTo(shape.Top, Land(prow, shape.Reach + off, turn * (shape.TipHalfWidth + off))) < CliffProwConfig.MinOpenDrop)
                    return false;
        }
        return true;
    }

    // Down to the land, or to the sea over it
    private static float DropTo(float top, float land) => top - MathF.Max(land, WorldGenerationConfig.SeaLevel);

    private static float Land(CliffProw prow, float along, float across)
    {
        var (x, z) = prow.At(along, across);
        return TerrainGenerator.LandHeightAt(x, z);
    }

    private static bool HoldsRoot(Biome biome) =>
        BiomeTraits.GrassFilled(biome) && !Wetlands.Wetland.IsWetland(biome) || biome == Biome.Frozen;

    // Open air all under the outer half
    private static bool HasRoom(CliffProw prow)
    {
        const int step = CliffProwConfig.SampleStep;
        for (var along = 0.5f * prow.Shape.Reach; along <= prow.Shape.Reach; along += step)
        {
            var half = prow.HalfWidthAt(along);
            for (var across = -half; across <= half; across += step)
            {
                var (px, pz) = prow.At(along, across);
                var (x, z) = ((int)MathF.Floor(px), (int)MathF.Floor(pz));
                var ground = (int)TerrainGenerator.LandHeightAt(x, z);
                if (!prow.TryColumn(x, z, ground, out var bottom, out _)) continue;
                var least = along > 0.7f * prow.Shape.Reach && MathF.Abs(across) < 0.5f * half
                    ? CliffProwConfig.MinGapUnderTip : CliffProwConfig.MinGapAnywhere;
                if (bottom - ground < least) return false;
                if (TerrainGenerator.BiomeAt(x, z) is Biome.Charred or Biome.Desert) return false;
            }
        }
        return true;
    }

    // No ledge path or trail raised by more than a step where the root lies right on it
    private static bool KeepsPaths(CliffProw prow)
    {
        const int step = CliffProwConfig.PathStep;
        for (var along = -(float)CliffProwConfig.BackBlocks; along <= 0.4f * prow.Shape.Reach; along += step)
        {
            var half = prow.HalfWidthAt(along) + step;
            for (var across = -half; across <= half; across += step)
            {
                var (px, pz) = prow.At(along, across);
                var (x, z) = ((int)MathF.Floor(px), (int)MathF.Floor(pz));
                var ground = (int)TerrainGenerator.LandHeight(x, z, out CraggyColumn range);
                if (!range.OnLedge && range.TrailFloor == TrailFloor.None) continue;
                if (prow.TryColumn(x, z, ground, out _, out var top) && CliffProwColumns.IsBuried(ground, top)
                    && top - ground > CliffProwConfig.MaxPathLift) return false;
            }
        }
        return true;
    }

    private static float Roll(ulong hash, int index, float min, float max) => MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));
}
