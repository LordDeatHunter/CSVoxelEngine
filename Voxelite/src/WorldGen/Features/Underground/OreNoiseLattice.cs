using System;
using System.Runtime.CompilerServices;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// The shared coarse-lattice sampler of the ore vein and gravel/sand pocket noise. A cell's value
/// is the trilinear blend, at the cell's center, of the noise at the 8 lattice points around it;
/// lattice points sit on world multiples of <see cref="Stride"/>, so neighboring chunks read the
/// same samples and agree at every seam. One more rule is part of the field's definition: a lattice
/// cell whose 8 corners are all at or below the threshold holds nothing (a trilinear blend never
/// exceeds its largest corner), which is what lets <see cref="Stamp{TRule}"/> skip whole cells.
/// <see cref="Stamp{TRule}"/> and the point query <see cref="Exceeds"/> apply that rule and call the
/// one <see cref="Trilinear"/> on the same integer lattice coordinates and the same fraction
/// expressions, so they agree bit for bit. A rule may shift the threshold per cell
/// (<see cref="IOreLatticeRule.ThresholdShift"/>, the cave biome richness): the stamp then tests each
/// host cell with <c>max &gt; t</c> and <c>blend &gt; t</c> for its own <c>t = threshold + shift</c>,
/// exactly what <see cref="Exceeds"/> tests when the caller passes that same sum, and it skips a whole
/// lattice cell only when its largest corner is at or below the threshold plus the rule's lowest shift.
/// A shift of 0 is the unshifted field bit for bit. The stamp samples every lattice point its host cells need in
/// AVX2 batches (<see cref="OpenSimplex2Batch"/>, PERF G18), each sample bit for bit the scalar noise
/// <see cref="Exceeds"/> reads. A pure function of world position and the noise, and thread-safe: the noise is
/// read-only after its reseed, and all scratch lives on the stack.
/// </summary>
internal static class OreNoiseLattice
{
    /// <summary>Lattice spacing in blocks (<see cref="WorldGenerationConfig.OreNoiseStride"/>).</summary>
    public const int Stride = WorldGenerationConfig.OreNoiseStride;

    private const int Mask = Stride - 1;
    private const int Cells = Chunk.Size / Stride;   // lattice cells per chunk axis
    private const int Grid = Cells + 1;              // lattice points per chunk axis, both faces included
    private const int GridSq = Grid * Grid;
    private const int GridCount = GridSq * Grid;
    private const int CellCount = Cells * Cells * Cells;
    private const float InvStride = 1f / Stride;

    static OreNoiseLattice() => ValidateStride(Stride, Chunk.Size);

    /// <summary>Throws unless <paramref name="stride"/> is a positive power of two dividing the chunk size.</summary>
    private static void ValidateStride(int stride, int chunkSize)
    {
        if (stride > 0 && (stride & (stride - 1)) == 0 && chunkSize % stride == 0) return;

        throw new InvalidOperationException(
            $"OreNoiseStride {stride} must be a positive power of two dividing the chunk size {chunkSize}.");
    }

    /// <summary>
    /// Whether the field of <paramref name="noise"/> at world cell (x, y, z) exceeds
    /// <paramref name="threshold"/>: exactly what <see cref="Stamp{TRule}"/> decides for that cell.
    /// </summary>
    public static bool Exceeds(OpenSimplex2Batch noise, int x, int y, int z, float threshold)
    {
        // Two's complement masking floors negatives too, so the base is the lattice point at or below
        var bx = x & ~Mask;
        var by = y & ~Mask;
        var bz = z & ~Mask;
        var c000 = noise.GetNoise(bx, by, bz);
        var c001 = noise.GetNoise(bx, by, bz + Stride);
        var c010 = noise.GetNoise(bx, by + Stride, bz);
        var c011 = noise.GetNoise(bx, by + Stride, bz + Stride);
        var c100 = noise.GetNoise(bx + Stride, by, bz);
        var c101 = noise.GetNoise(bx + Stride, by, bz + Stride);
        var c110 = noise.GetNoise(bx + Stride, by + Stride, bz);
        var c111 = noise.GetNoise(bx + Stride, by + Stride, bz + Stride);
        if (!MayExceed(c000, c001, c010, c011, c100, c101, c110, c111, threshold)) return false;

        var fx = ((x & Mask) + 0.5f) * InvStride;
        var fy = ((y & Mask) + 0.5f) * InvStride;
        var fz = ((z & Mask) + 0.5f) * InvStride;
        return Trilinear(c000, c001, c010, c011, c100, c101, c110, c111, fx, fy, fz) > threshold;
    }

    /// <summary>
    /// Replaces every host cell of the chunk at world origin (worldX0, worldY0, worldZ0) whose field
    /// exceeds <paramref name="threshold"/> with <paramref name="rule"/>'s replacement. Lattice cells
    /// holding no host are never sampled, and lattice points are sampled lazily, once each.
    /// </summary>
    public static void Stamp<TRule>(ushort[] blocks, OpenSimplex2Batch noise, float threshold,
        int worldX0, int worldY0, int worldZ0, TRule rule) where TRule : struct, IOreLatticeRule
    {
        Span<bool> hostCells = stackalloc bool[CellCount];
        var anyHost = false;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            if (!rule.IsHost(blocks[Chunk.Idx(x, y, z)], x, y, z)) continue;

            hostCells[CellOf(x, y, z)] = true;
            anyHost = true;
        }

        if (anyHost) StampHostCells(blocks, noise, threshold, worldX0, worldY0, worldZ0, rule, hostCells);
    }

    /// <summary>The lattice cells per chunk, the length of a host-cell mask.</summary>
    public const int HostCellCount = CellCount;

    /// <summary>The index in a host-cell mask of the lattice cell holding chunk-local cell (x, y, z).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CellOf(int x, int y, int z) => (x / Stride) * Cells * Cells + (y / Stride) * Cells + z / Stride;

    /// <summary>
    /// <see cref="Stamp{TRule}"/> with its host scan done by the caller: <paramref name="hostCells"/> marks
    /// (by <see cref="CellOf"/>) every lattice cell holding a cell <paramref name="rule"/> hosts, and may mark more,
    /// since every cell is tested against the rule again. One scan can then serve several deposits.
    /// </summary>
    public static void StampHostCells<TRule>(ushort[] blocks, OpenSimplex2Batch noise, float threshold,
        int worldX0, int worldY0, int worldZ0, TRule rule, ReadOnlySpan<bool> hostCells)
        where TRule : struct, IOreLatticeRule =>
        StampHostCells(blocks, noise, threshold, worldX0, worldY0, worldZ0, rule, hostCells, default);

    /// <summary>
    /// <see cref="StampHostCells{TRule}(ushort[], OpenSimplex2Batch, float, int, int, int, TRule, ReadOnlySpan{bool})"/>
    /// that also marks in <paramref name="written"/> (by <see cref="CellOf"/>, when not empty) every lattice cell in
    /// which it replaced a block, so a shared host scan (<see cref="OreHostScan"/>) can rescan just those.
    /// </summary>
    public static void StampHostCells<TRule>(ushort[] blocks, OpenSimplex2Batch noise, float threshold,
        int worldX0, int worldY0, int worldZ0, TRule rule, ReadOnlySpan<bool> hostCells, Span<bool> written)
        where TRule : struct, IOreLatticeRule
    {
        // The lattice points some host cell's corners need: exactly the ones a lazy sampling would read
        Span<bool> needed = stackalloc bool[GridCount];
        for (var cx = 0; cx < Cells; cx++)
        for (var cy = 0; cy < Cells; cy++)
        for (var cz = 0; cz < Cells; cz++)
        {
            if (!hostCells[cx * Cells * Cells + cy * Cells + cz]) continue;

            var corner = cx * GridSq + cy * Grid + cz;
            needed[corner] = true;
            needed[corner + 1] = true;
            needed[corner + Grid] = true;
            needed[corner + Grid + 1] = true;
            needed[corner + GridSq] = true;
            needed[corner + GridSq + 1] = true;
            needed[corner + GridSq + Grid] = true;
            needed[corner + GridSq + Grid + 1] = true;
        }

        Span<float> samples = stackalloc float[GridCount];
        SampleNeeded(noise, needed, samples, worldX0, worldY0, worldZ0);

        for (var cx = 0; cx < Cells; cx++)
        for (var cy = 0; cy < Cells; cy++)
        for (var cz = 0; cz < Cells; cz++)
        {
            var cell = cx * Cells * Cells + cy * Cells + cz;
            if (!hostCells[cell]) continue;

            if (StampCell(blocks, threshold, worldX0, worldY0, worldZ0, rule, samples, cx, cy, cz) && !written.IsEmpty)
                written[cell] = true;
        }
    }

    /// <summary>
    /// The noise at every <paramref name="needed"/> lattice point of the chunk at world origin (worldX0, worldY0,
    /// worldZ0) into <paramref name="samples"/>, in batches; the other points are left alone.
    /// </summary>
    private static void SampleNeeded(OpenSimplex2Batch noise, ReadOnlySpan<bool> needed, Span<float> samples,
        int worldX0, int worldY0, int worldZ0)
    {
        const int batch = 8 * OpenSimplex2Batch.Lanes;
        Span<float> xs = stackalloc float[batch];
        Span<float> ys = stackalloc float[batch];
        Span<float> zs = stackalloc float[batch];
        Span<float> values = stackalloc float[batch];
        Span<int> points = stackalloc int[batch];
        var count = 0;
        for (var gx = 0; gx < Grid; gx++)
        for (var gy = 0; gy < Grid; gy++)
        for (var gz = 0; gz < Grid; gz++)
        {
            var point = gx * GridSq + gy * Grid + gz;
            if (!needed[point]) continue;

            // The same int coordinates a GetNoise(int, int, int) call converts
            xs[count] = worldX0 + gx * Stride;
            ys[count] = worldY0 + gy * Stride;
            zs[count] = worldZ0 + gz * Stride;
            points[count++] = point;
            if (count < batch) continue;

            Flush(noise, xs, ys, zs, values, points, samples);
            count = 0;
        }

        if (count > 0)
            Flush(noise, xs[..count], ys[..count], zs[..count], values[..count], points[..count], samples);
    }

    private static void Flush(OpenSimplex2Batch noise, ReadOnlySpan<float> xs, ReadOnlySpan<float> ys,
        ReadOnlySpan<float> zs, Span<float> values, ReadOnlySpan<int> points, Span<float> samples)
    {
        noise.GetNoise(xs, ys, zs, values);
        for (var i = 0; i < points.Length; i++)
            samples[points[i]] = values[i];
    }

    /// <summary>Stamps the host cells of one lattice cell (cx, cy, cz) of a chunk from its sampled corners; whether it
    /// replaced any.</summary>
    private static bool StampCell<TRule>(ushort[] blocks, float threshold,
        int worldX0, int worldY0, int worldZ0, TRule rule, ReadOnlySpan<float> samples, int cx, int cy, int cz)
        where TRule : struct, IOreLatticeRule
    {
        var corner = cx * GridSq + cy * Grid + cz;
        var c000 = samples[corner];
        var c001 = samples[corner + 1];
        var c010 = samples[corner + Grid];
        var c011 = samples[corner + Grid + 1];
        var c100 = samples[corner + GridSq];
        var c101 = samples[corner + GridSq + 1];
        var c110 = samples[corner + GridSq + Grid];
        var c111 = samples[corner + GridSq + Grid + 1];
        var max = Max(c000, c001, c010, c011, c100, c101, c110, c111);
        // No cell's threshold is below threshold + MinThresholdShift (float addition is monotone)
        if (max <= threshold + rule.MinThresholdShift) return false;

        var replaced = false;
        var x0 = cx * Stride;
        var y0 = cy * Stride;
        var z0 = cz * Stride;
        for (var x = x0; x < x0 + Stride; x++)
        for (var y = y0; y < y0 + Stride; y++)
        for (var z = z0; z < z0 + Stride; z++)
        {
            var i = Chunk.Idx(x, y, z);
            if (!rule.IsHost(blocks[i], x, y, z)) continue;

            // The cell's own threshold, and Exceeds' two tests on it: the corner rule, then the blend
            var t = threshold + rule.ThresholdShift(x, y, z);
            if (max <= t) continue;

            // The same fraction expression as Exceeds: the chunk origin is a lattice multiple
            var fx = ((x & Mask) + 0.5f) * InvStride;
            var fy = ((y & Mask) + 0.5f) * InvStride;
            var fz = ((z & Mask) + 0.5f) * InvStride;
            if (Trilinear(c000, c001, c010, c011, c100, c101, c110, c111, fx, fy, fz) <= t) continue;

            blocks[i] = rule.Replacement(worldX0 + x, worldY0 + y, worldZ0 + z);
            replaced = true;
        }

        return replaced;
    }

    /// <summary>Whether the largest of the 8 corners is above the threshold.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MayExceed(float c000, float c001, float c010, float c011,
        float c100, float c101, float c110, float c111, float threshold) =>
        Max(c000, c001, c010, c011, c100, c101, c110, c111) > threshold;

    /// <summary>The largest of the 8 corners.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Max(float c000, float c001, float c010, float c011,
        float c100, float c101, float c110, float c111) =>
        MathF.Max(MathF.Max(MathF.Max(c000, c001), MathF.Max(c010, c011)),
            MathF.Max(MathF.Max(c100, c101), MathF.Max(c110, c111)));

    /// <summary>
    /// Trilinear blend of the corners cXYZ at fraction (fx, fy, fz): lerped in z, then y, then x,
    /// the order <see cref="NoiseCaves"/> uses. The hell caverns blend their lattice with it too.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float Trilinear(float c000, float c001, float c010, float c011,
        float c100, float c101, float c110, float c111, float fx, float fy, float fz)
    {
        var x0y0 = c000 + (c001 - c000) * fz;
        var x0y1 = c010 + (c011 - c010) * fz;
        var x1y0 = c100 + (c101 - c100) * fz;
        var x1y1 = c110 + (c111 - c110) * fz;

        var x0 = x0y0 + (x0y1 - x0y0) * fy;
        var x1 = x1y0 + (x1y1 - x1y0) * fy;
        return x0 + (x1 - x0) * fx;
    }
}
