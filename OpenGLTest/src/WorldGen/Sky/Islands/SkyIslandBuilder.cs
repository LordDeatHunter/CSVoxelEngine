using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// Builds an island's land from its plan. The density of its lobes and tubes, softly joined and bent by a broad and a
/// fine 3D noise, is taken on a lattice of <see cref="SkyIslandBodyConfig.LatticeBlocks"/> and interpolated between, so
/// the hull comes out smooth and rounded; a cell is land where it is positive. Then the columns' runs of cells become
/// spans, only the biggest connected body is kept (a sliver the noise cut off is dropped), and the feature is built in.
/// Works in blocks from the island's center with noises read at a place of its own, so a body is the same wherever it
/// stands. Pure and thread-safe; its scratch is per thread.
/// </summary>
internal static class SkyIslandBuilder
{
    private const int Step = SkyIslandBodyConfig.LatticeBlocks;
    private const int Outside = -1;

    /// <summary>The noises: the broad and the fine bend, the relief of the land and
    /// its knolls. Built by <see cref="Reseed"/>.</summary>
    private static FastNoiseLite _bend, _rough, _relief, _knolls;

    static SkyIslandBuilder() => Reseed();

    /// <summary>Builds the noises from the current seed (static constructor and <see cref="SkyIslands.Reseed"/>).</summary>
    internal static void Reseed()
    {
        _bend = TerrainGenerator.MakeNoise(227, 1f);
        _rough = TerrainGenerator.MakeNoise(228, 1f / SkyIslandBodyConfig.FineWavelength);
        _relief = TerrainGenerator.MakeNoise(229, 1f, octaves: 2);
        _knolls = TerrainGenerator.MakeNoise(238, 1f / SkyIslandBodyConfig.KnollWavelength, octaves: 2);
    }

    // One thread's lattice and column masks, grown to the largest island it built
    private sealed class Scratch
    {
        internal float[] Lattice = [];
        internal ulong[] Cells = [];
    }

    [ThreadStatic] private static Scratch? t_scratch;

    internal static SkyIslandBody Build(SkyIslandPlan plan)
    {
        var scratch = t_scratch ??= new Scratch();
        // The box round the plan's bounds, in whole lattice steps
        var half = (plan.Radius + Step - 1) / Step;
        var low = -((plan.Drop + Step - 1) / Step);
        var layers = (plan.Rise + Step - 1) / Step - low;
        var wide = 2 * half;
        SampleLattice(plan, scratch, wide + 1, layers + 1, half, low);
        FillCells(scratch, wide, layers, out var words);

        var side = wide * Step;
        var spans = CollectSpans(scratch.Cells, side, words, plan.Y + low * Step, plan, half * Step, out var first);
        KeepLargestBody(side, ref first, ref spans);
        return Finish(plan, plan.X - half * Step, plan.Z - half * Step, side, first, spans);
    }

    private static void SampleLattice(SkyIslandPlan plan, Scratch scratch, int across, int up, int half, int low)
    {
        var count = across * across * up;
        if (scratch.Lattice.Length < count) scratch.Lattice = new float[count];
        var lattice = scratch.Lattice;

        // The island's own place in the noises
        var ox = SplitMix64.Unit(plan.Hash, 41) * 9000f;
        var oy = SplitMix64.Unit(plan.Hash, 42) * 9000f;
        var oz = SplitMix64.Unit(plan.Hash, 43) * 9000f;
        var bend = 1f / (plan.Size * SkyIslandBodyConfig.BroadWavelengthShare);
        var hills = 1f / Math.Clamp(plan.Size * 1.1f, 26f, 70f);
        var knolls = SkyIslandForms.KnollsOf(plan.Size);
        var i = 0;
        for (var ix = 0; ix < across; ix++)
        for (var iz = 0; iz < across; iz++)
        {
            float x = (ix - half) * Step, z = (iz - half) * Step;
            // Squared, so much of the land lies low and gentle and a part of it stands up as hills
            var hill = MathUtils.Clamp01(0.5f + 0.62f * _relief.GetNoise(ox + x * hills, oz + z * hills));
            var relief = SkyIslandPlan.MinRelief + (SkyIslandPlan.MaxRelief - SkyIslandPlan.MinRelief) * hill * hill;
            var knoll = knolls * _knolls.GetNoise(ox + x, oz + z);
            for (var iy = 0; iy < up; iy++, i++)
            {
                float y = (iy + low) * Step;
                var density = Parts(plan, x, y - knoll, z, relief);
                // Past the noise's reach nothing can turn; and the noise fades out before it, so no land leaves the bounds
                if (density > -SkyIslandPlan.NoiseReach && density < SkyIslandBodyConfig.BroadNoise + SkyIslandBodyConfig.FineNoise)
                {
                    var noise = SkyIslandBodyConfig.BroadNoise * _bend.GetNoise(ox + x * bend, oy + y * bend, oz + z * bend)
                                + SkyIslandBodyConfig.FineNoise * _rough.GetNoise(ox + x, oy + y, oz + z);
                    density += noise * MathUtils.Clamp01((density + SkyIslandPlan.NoiseReach) * 8f);
                }

                lattice[i] = Cut(plan, x, y, z, density);
            }
        }
    }

    // The solid parts softly joined
    private static float Parts(SkyIslandPlan plan, float x, float y, float z, float relief)
    {
        var density = -8f;
        foreach (ref readonly var lobe in plan.Lobes.AsSpan())
            density = Join(density, lobe.DensityAt(x, y, z, relief));
        foreach (ref readonly var tube in plan.Tubes.AsSpan())
            // Rock a touch over its radius, so the noise thins a neck without cutting it
            if (!tube.Hollow) density = Join(density, tube.DensityAt(x, y, z) + 0.12f);
        return density;
    }

    // The holes taken out, whose walls the noise has no say in, and nothing left in the outermost layer of the box
    private static float Cut(SkyIslandPlan plan, float x, float y, float z, float density)
    {
        foreach (ref readonly var tube in plan.Tubes.AsSpan())
            if (tube.Hollow) density = MathF.Min(density, -tube.DensityAt(x, y, z));
        const int margin = SkyIslandPlan.Margin;
        var reach = plan.Radius - margin;
        return y > plan.Rise - margin || y < margin - plan.Drop || x * x + z * z > reach * reach ? MathF.Min(density, Outside) : density;
    }

    private static float Join(float a, float b)
    {
        var near = SkyIslandBodyConfig.LobeBlend - MathF.Abs(a - b);
        var high = MathF.Max(a, b);
        return near <= 0f ? high : high + near * near * 0.25f / SkyIslandBodyConfig.LobeBlend;
    }

    // One bit per cell, column after column: the lattice interpolated
    private static void FillCells(Scratch scratch, int wide, int layers, out int words)
    {
        var side = wide * Step;
        words = (layers * Step + 63) / 64;
        var count = side * side * words;
        if (scratch.Cells.Length < count) scratch.Cells = new ulong[count];
        else Array.Clear(scratch.Cells, 0, count);
        var lattice = scratch.Lattice;
        var up = layers + 1;
        var row = (wide + 1) * up;
        Span<float> corner = stackalloc float[8];
        for (var ix = 0; ix < wide; ix++)
        for (var iz = 0; iz < wide; iz++)
        for (var iy = 0; iy < layers; iy++)
        {
            var at = ix * row + iz * up + iy;
            (corner[0], corner[1], corner[2], corner[3]) = (lattice[at], lattice[at + 1], lattice[at + up], lattice[at + up + 1]);
            at += row;
            (corner[4], corner[5], corner[6], corner[7]) = (lattice[at], lattice[at + 1], lattice[at + up], lattice[at + up + 1]);
            var solid = 0;
            foreach (var c in corner)
                if (c > 0f) solid++;
            if (solid == 0) continue;
            FillBlock(scratch.Cells, side, words, ix * Step, iz * Step, iy * Step, corner, solid == 8);
        }
    }

    // The cells between eight lattice points, read at their middles
    private static void FillBlock(ulong[] cells, int side, int words, int x0, int z0, int y0, ReadOnlySpan<float> corner, bool whole)
    {
        const ulong Full = (1UL << Step) - 1;
        for (var x = 0; x < Step; x++)
        {
            var fx = (x + 0.5f) / Step;
            float c00 = corner[0] + (corner[4] - corner[0]) * fx, c01 = corner[1] + (corner[5] - corner[1]) * fx;
            float c10 = corner[2] + (corner[6] - corner[2]) * fx, c11 = corner[3] + (corner[7] - corner[3]) * fx;
            for (var z = 0; z < Step; z++)
            {
                var bits = Full;
                if (!whole)
                {
                    var fz = (z + 0.5f) / Step;
                    float bottom = c00 + (c10 - c00) * fz, top = c01 + (c11 - c01) * fz;
                    bits = 0;
                    for (var y = 0; y < Step; y++)
                        if (bottom + (top - bottom) * ((y + 0.5f) / Step) > 0f) bits |= 1UL << y;
                }

                // A step is a power of two, so a block's cells never straddle two words
                cells[((x0 + x) * side + z0 + z) * words + (y0 >> 6)] |= bits << (y0 & 63);
            }
        }
    }

    // Every column's runs of cells as spans in world rows, low gaps closed and slivers dropped
    private static List<SkySpan> CollectSpans(ulong[] cells, int side, int words, int worldY0, SkyIslandPlan plan, int half, out int[] first)
    {
        first = new int[side * side + 1];
        var spans = new List<SkySpan>(side * side);
        for (var column = 0; column < side * side; column++)
        {
            first[column] = spans.Count;
            var y = 0;
            while (NextRun(cells.AsSpan(column * words, words), ref y, out var from, out var to))
            {
                int bottom = worldY0 + from, top = worldY0 + to;
                if (plan.Stalactites)
                    bottom = Math.Max(plan.Y - plan.Drop, bottom - DripAt(plan.X - half + column / side, plan.Z - half + column % side, top - bottom));
                if (spans.Count > first[column] && bottom - spans[^1].Top - 1 < SkyIslandBodyConfig.MinSpanGap)
                {
                    spans[^1] = new SkySpan(spans[^1].Bottom, top);
                    continue;
                }

                if (top - bottom + 1 < SkyIslandBodyConfig.MinSpanCells) continue;
                // One span too many: the lowest goes
                if (spans.Count - first[column] == SkyIslandBodyConfig.MaxSpansPerColumn) spans.RemoveAt(first[column]);
                spans.Add(new SkySpan(bottom, top));
            }
        }

        first[^1] = spans.Count;
        return spans;
    }

    // How far a stalactite hangs under a column of the given thickness
    private static int DripAt(int x, int z, int thickness)
    {
        const float threshold = SkyIslandConfig.IslandStalactiteThreshold;
        var noise = SkyIslands.StalactiteNoise.GetNoise(x, z);
        return noise <= threshold ? 0
            : (int)((noise - threshold) / (1f - threshold) * SkyIslandConfig.IslandStalactiteMax * MathUtils.Clamp01(thickness / 14f));
    }

    // The next run of set bits from y on
    private static bool NextRun(ReadOnlySpan<ulong> column, ref int y, out int from, out int to)
    {
        from = Seek(column, y, true);
        to = -1;
        if (from < 0) return false;
        var end = Seek(column, from, false);
        y = end < 0 ? column.Length * 64 : end;
        to = y - 1;
        return true;
    }

    private static int Seek(ReadOnlySpan<ulong> column, int y, bool set)
    {
        for (var word = y >> 6; word < column.Length; word++)
        {
            var bits = set ? column[word] : ~column[word];
            if (word == y >> 6) bits &= ulong.MaxValue << (y & 63);
            if (bits != 0) return word * 64 + BitOperations.TrailingZeroCount(bits);
        }

        return -1;
    }

    // Drops every span that is not part of the biggest body: two spans touch where neighboring columns share a row
    private static void KeepLargestBody(int side, ref int[] first, ref List<SkySpan> spans)
    {
        var parent = new int[spans.Count];
        for (var i = 0; i < parent.Length; i++) parent[i] = i;
        for (var column = 0; column < side * side; column++)
        {
            if (first[column] == first[column + 1]) continue;
            if (column % side != 0) Link(first, spans, parent, column, column - 1);
            if (column >= side) Link(first, spans, parent, column, column - side);
        }

        var cells = new int[spans.Count];
        var best = 0;
        for (var i = 0; i < parent.Length; i++)
        {
            var root = Root(parent, i);
            cells[root] += spans[i].Top - spans[i].Bottom + 1;
            if (cells[root] > cells[best]) best = root;
        }

        var kept = new List<SkySpan>(spans.Count);
        for (var column = 0; column < side * side; column++)
        {
            var from = first[column];
            first[column] = kept.Count;
            for (var i = from; i < first[column + 1]; i++)
                if (Root(parent, i) == best) kept.Add(spans[i]);
        }

        first[^1] = kept.Count;
        spans = kept;
    }

    private static void Link(int[] first, List<SkySpan> spans, int[] parent, int a, int b)
    {
        for (var i = first[a]; i < first[a + 1]; i++)
        for (var j = first[b]; j < first[b + 1]; j++)
            if (spans[i].Bottom <= spans[j].Top && spans[j].Bottom <= spans[i].Top)
                parent[Root(parent, i)] = Root(parent, j);
    }

    private static int Root(int[] parent, int i)
    {
        while (parent[i] != i) i = parent[i] = parent[parent[i]];
        return i;
    }

    // Trims the box to the land and builds the feature in
    private static SkyIslandBody Finish(SkyIslandPlan plan, int x0, int z0, int side, int[] first, List<SkySpan> spans)
    {
        int minX = side, minZ = side, maxX = -1, maxZ = -1;
        for (var column = 0; column < side * side; column++)
        {
            if (first[column] == first[column + 1]) continue;
            minX = Math.Min(minX, column / side);
            maxX = Math.Max(maxX, column / side);
            minZ = Math.Min(minZ, column % side);
            maxZ = Math.Max(maxZ, column % side);
        }

        var biome = SkyBiomes.At(plan.X + 0.5f, plan.Z + 0.5f);
        if (maxX < 0) return new SkyIslandBody(x0, z0, 0, 0, [0], [], biome);
        int sizeX = maxX - minX + 1, sizeZ = maxZ - minZ + 1;
        var trimmed = new int[sizeX * sizeZ + 1];
        var land = new SkySpan[spans.Count];
        var count = 0;
        for (var x = 0; x < sizeX; x++)
        for (var z = 0; z < sizeZ; z++)
        {
            trimmed[x * sizeZ + z] = count;
            var column = (x + minX) * side + z + minZ;
            for (var i = first[column]; i < first[column + 1]; i++) land[count++] = spans[i];
        }

        trimmed[^1] = count;
        return SkyIslandFeatures.Build(plan, new SkyIslandBody(x0 + minX, z0 + minZ, sizeX, sizeZ, trimmed, land, biome));
    }
}
