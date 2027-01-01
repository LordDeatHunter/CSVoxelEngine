using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Chambers;

namespace VoxelEngine.WorldGen;

/// <summary>
/// 3D-noise caves: "cheese" rooms where a low-frequency field is high, "spaghetti" tunnels along
/// the curves where two fields are both near zero (a wide and a narrow variant), and rare flat
/// caverns deep down (Legacy only: a Dynamic world's large caves are the <see cref="ChamberCaves"/>, and there every
/// noise cave tapers out over the barrier, <see cref="BarrierFade"/>, instead of running onto its flat top). Every field is sampled on a coarse lattice per chunk and trilinearly
/// interpolated per block before thresholding, so the cost is a few hundred noise evaluations
/// per chunk instead of tens of thousands. Twelve channels: eleven cave fields and a shape scale
/// (seed offset 182, CB-2), sampled only in a chunk holding a cave sub-biome,
/// which scales that sub-biome's <see cref="CaveShape"/> boosts per region; plain and frozen echo cells
/// use the regular fields, while desert cells use elongated tunnels and bounded pockets. All carving is a pure function of world position, the column data and
/// the cave biome map (itself a pure function of position), so neighboring chunks agree at their
/// borders without any shared state.
/// </summary>
public static class NoiseCaves
{
    private const int Stride = WorldGenerationConfig.CaveNoiseStride;
    private const int Grid = Chunk.Size / Stride + 1;      // lattice points per axis, both chunk faces included
    private const int GridSq = Grid * Grid;
    private const int GridCount = Grid * GridSq;
    private const float InvStride = 1f / Stride;

    // Channel slots in the sample buffer
    private const int ChCheese = 0;
    private const int ChSpaghettiA = 1;
    private const int ChSpaghettiB = 2;
    private const int ChThickness = 3;
    private const int ChNarrowA = 4;
    private const int ChNarrowB = 5;
    private const int ChCavern = 6;
    private const int ChNarrowMask = 7;
    private const int ChShapeScale = 8;
    private const int ChPocket = 9;
    private const int ChDesertA = 10;
    private const int ChDesertB = 11;
    private const int Channels = 12;

    // Batched (AVX2) twins of the scalar noise: the lattice is sampled a whole channel at a time
    private static OpenSimplex2Batch Cheese;
    private static OpenSimplex2Batch SpaghettiA;
    private static OpenSimplex2Batch SpaghettiB;
    private static OpenSimplex2Batch Thickness;
    private static OpenSimplex2Batch NarrowA;
    private static OpenSimplex2Batch NarrowB;
    private static OpenSimplex2Batch NarrowMask;
    private static OpenSimplex2Batch Cavern;
    private static OpenSimplex2Batch ShapeScale;
    private static OpenSimplex2Batch Pocket;

    // The ramps that depend on depth alone, tabulated per whole block of depth (a carved cell's depth is an
    // integer, so a lookup returns the very float the ramp computes). Each ramp is flat past its end edge (the
    // smoothstep clamps to exactly 1), so a deeper cell reads the last entry
    private static readonly int MaxRampDepth = (int)MathF.Ceiling(MathF.Max(
        MathF.Max(WorldGenerationConfig.CaveSurfaceFadeEnd, WorldGenerationConfig.CheeseDepthEnd),
        MathF.Max(WorldGenerationConfig.CavePocketDepthEnd, WorldGenerationConfig.CavernDepthEnd)));
    private static readonly float[] SurfaceFadeByDepth = Tabulate(depth =>
        MathUtils.SmoothStep(WorldGenerationConfig.CaveSurfaceFadeStart, WorldGenerationConfig.CaveSurfaceFadeEnd, depth));
    private static readonly float[] CheeseThresholdByDepth = Tabulate(depth => MathUtils.Lerp(
        WorldGenerationConfig.CheeseThresholdShallow,
        WorldGenerationConfig.CheeseThresholdDeep,
        MathUtils.SmoothStep(WorldGenerationConfig.CheeseDepthStart, WorldGenerationConfig.CheeseDepthEnd, depth)));
    private static readonly float[] PocketThresholdByDepth = Tabulate(PocketThreshold);
    private static readonly float[] CavernScaleByDepth = Tabulate(depth =>
        MathUtils.SmoothStep(WorldGenerationConfig.CavernDepthStart, WorldGenerationConfig.CavernDepthEnd, depth));

    static NoiseCaves() => Reseed();

    /// <summary>
    /// Builds every cave noise field from the current <see cref="WorldGenerationConfig.Seed"/>: once
    /// from the static constructor, and again by <see cref="WorldSeed.Apply"/> while no worker runs.
    /// </summary>
    internal static void Reseed()
    {
        Cheese = TerrainNoise.MakeBatchNoise(101, WorldGenerationConfig.CheeseFrequency, octaves: 2);
        SpaghettiA = TerrainNoise.MakeBatchNoise(111, WorldGenerationConfig.SpaghettiFrequency);
        SpaghettiB = TerrainNoise.MakeBatchNoise(112, WorldGenerationConfig.SpaghettiFrequency);
        Thickness = TerrainNoise.MakeBatchNoise(113, WorldGenerationConfig.SpaghettiThicknessFrequency);
        NarrowA = TerrainNoise.MakeBatchNoise(121, WorldGenerationConfig.NarrowSpaghettiFrequency);
        NarrowB = TerrainNoise.MakeBatchNoise(122, WorldGenerationConfig.NarrowSpaghettiFrequency);
        NarrowMask = TerrainNoise.MakeBatchNoise(123, WorldGenerationConfig.NarrowSpaghettiMaskFrequency);
        Cavern = TerrainNoise.MakeBatchNoise(131, WorldGenerationConfig.CavernFrequency);
        ShapeScale = TerrainNoise.MakeBatchNoise(182, WorldGenerationConfig.CaveShapeScaleFrequency);
        Pocket = TerrainNoise.MakeBatchNoise(187, WorldGenerationConfig.CavePocketFrequency, octaves: 2);
    }

    /// <summary>
    /// Clears cave air out of a freshly filled chunk. <paramref name="blocks"/> is the chunk's
    /// block array (Chunk.Idx layout) and (worldX0, worldY0, worldZ0) its lowest corner.
    /// <paramref name="caves"/> is the chunk's cave biome map, null when every cell is plain.
    /// </summary>
    /// <paramref name="keep"/> is the chamber caves' keep mask (<see cref="ChamberCaves.Carve"/>): a cell it marks is
    /// never cleared. Null keeps nothing.
    public static void Carve(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0,
        CaveBiomeMap? caves = null, ulong[]? keep = null)
    {
        var samples = ArrayPool<float>.Shared.Rent(Channels * GridCount);
        try
        {
            var withShape = caves is not null && caves.AnySubBiome;
            var withDesert = caves is not null && caves.Has(CaveBiome.DesertEcho);
            SampleLattice(samples, worldX0, worldY0, worldZ0, withShape, withDesert);
            CarveBlocks(blocks, column, worldX0, worldY0, worldZ0, samples, caves, withShape, withDesert, keep);
        }
        finally
        {
            ArrayPool<float>.Shared.Return(samples);
        }
    }

    // A Dynamic world has no deep caverns: they ran into one endless bowl in the magma-touched deep, and its large caves
    // are the chambers
    private static bool HasCaverns => WorldSeed.Profile != WorldGenProfile.Dynamic;

    // Lattice points sit on world coordinates that are multiples of Stride, so adjacent chunks
    // sample identical values along their shared face. The shape channel is read only by a sub-biome
    // cell, so a chunk without one never samples it. Each channel is one batched call over the whole
    // lattice, its coordinates (world x, y scaled per channel, z) laid out in sample order
    private static void SampleLattice(float[] samples, int worldX0, int worldY0, int worldZ0, bool withShape, bool withDesert)
    {
        Span<float> xs = stackalloc float[GridCount];
        Span<float> ys = stackalloc float[GridCount];
        Span<float> zs = stackalloc float[GridCount];
        Span<float> scaled = stackalloc float[GridCount];
        for (var gx = 0; gx < Grid; gx++)
        for (var gy = 0; gy < Grid; gy++)
        for (var gz = 0; gz < Grid; gz++)
        {
            var g = gx * GridSq + gy * Grid + gz;
            xs[g] = worldX0 + gx * Stride;
            ys[g] = worldY0 + gy * Stride;
            zs[g] = worldZ0 + gz * Stride;
        }

        Sample(Cheese, xs, ScaleInto(scaled, ys, WorldGenerationConfig.CheeseYScale), zs, samples, ChCheese);
        if (HasCaverns) Sample(Cavern, xs, ScaleInto(scaled, ys, WorldGenerationConfig.CavernYScale), zs, samples, ChCavern);
        Sample(Pocket, xs, ScaleInto(scaled, ys, WorldGenerationConfig.CavePocketYScale), zs, samples, ChPocket);
        Sample(Thickness, xs, ys, zs, samples, ChThickness);
        Sample(NarrowMask, xs, ys, zs, samples, ChNarrowMask);
        if (withShape) Sample(ShapeScale, xs, ys, zs, samples, ChShapeScale);

        // The four tunnel fields share the spaghetti y scale, which is the last one written to the scratch
        ScaleInto(scaled, ys, WorldGenerationConfig.SpaghettiYScale);
        Sample(SpaghettiA, xs, scaled, zs, samples, ChSpaghettiA);
        Sample(SpaghettiB, xs, scaled, zs, samples, ChSpaghettiB);
        Sample(NarrowA, xs, scaled, zs, samples, ChNarrowA);
        Sample(NarrowB, xs, scaled, zs, samples, ChNarrowB);
        if (!withDesert) return;

        // The desert's elongated tunnels: the spaghetti fields stretched along x
        ScaleInto(xs, xs, WorldGenerationConfig.DesertTunnelXScale);
        Sample(SpaghettiA, xs, scaled, zs, samples, ChDesertA);
        Sample(SpaghettiB, xs, scaled, zs, samples, ChDesertB);
    }

    private static Span<float> ScaleInto(Span<float> into, ReadOnlySpan<float> values, float scale)
    {
        for (var i = 0; i < values.Length; i++)
            into[i] = values[i] * scale;
        return into;
    }

    private static void Sample(OpenSimplex2Batch noise, ReadOnlySpan<float> xs, ReadOnlySpan<float> ys, ReadOnlySpan<float> zs,
        float[] samples, int channel) =>
        noise.GetNoise(xs, ys, zs, samples.AsSpan(channel * GridCount, GridCount));

    // One z slice of every sampled channel, blended along z and then y for each lattice x and block y:
    // [channel][gx 0..Grid-1][y 0..Size-1]. A cell then needs only the trilinear blend's last step, along x
    private const int SliceRow = Chunk.Size;
    private const int SliceChannel = Grid * SliceRow;

    // The cells of one z slice are carved from the same z-then-y blends, so each is computed once per slice
    // (Grid x Grid z-blends and Grid x Size y-blends a channel) instead of seven blends a cell and channel. The
    // operations and their order per value are the per-cell trilinear blend's (z, then y, then x), so the carve
    // is bit-identical to blending each cell from its 8 lattice corners. A slice with no
    // gated solid cell never blends at all. A block column is then decided whole (CavesOf), and only the cells of the
    // echo caves' tubes one by one
    private static void CarveBlocks(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0, float[] samples,
        CaveBiomeMap? caves, bool withShape, bool withDesert, ulong[]? keep)
    {
        Span<float> slice = stackalloc float[Channels * SliceChannel];
        Span<float> fade = stackalloc float[Chunk.Size];
        for (var y = 0; y < Chunk.Size; y++) fade[y] = BarrierFade(worldY0 + y);
        Span<float> gates = stackalloc float[Chunk.Size];
        Span<float> cheeseThresholds = stackalloc float[Chunk.Size];
        Span<float> pocketThresholds = stackalloc float[Chunk.Size];
        Span<float> cheeseBoosts = stackalloc float[Chunk.Size];
        Span<float> tunnelBoosts = stackalloc float[Chunk.Size];
        var tubes = caves is not null && (withDesert || caves.Has(CaveBiome.JungleEcho));
        for (var z = 0; z < Chunk.Size; z++)
        {
            var gz = z / Stride;
            var fz = ((z % Stride) + 0.5f) * InvStride;
            var blended = false;

            for (var x = 0; x < Chunk.Size; x++)
            {
                var col = (x << Chunk.SizeShift) | z;
                var height = column.CarveTop(col);
                var entrance = column.EntranceWeight[col];
                var intensity = column.CaveIntensity[col];

                var gx = x / Stride;
                var fx = ((x % Stride) + 0.5f) * InvStride;

                // Bit y set: a solid cell under the surface gate. Above the surface all is air already
                var solid = 0u;
                // Those of them only the scalar rule knows: every cell where there are deep caverns, else the desert's and
                // the jungle's tubes
                var scalar = 0u;
                var top = Math.Min(height - worldY0, Chunk.SizeMask);
                for (var y = 0; y <= top; y++)
                {
                    var idx = Chunk.Idx(x, y, z);
                    if (blocks[idx] == BlockType.Air || ChamberCaves.IsKept(keep, idx)) continue;

                    // Surface gate: caves close up near the surface unless this is an entrance zone
                    var ramp = Math.Min(height - (worldY0 + y), MaxRampDepth);
                    var gate = MathF.Max(SurfaceFadeByDepth[ramp], entrance) * fade[y];
                    if (gate <= 0f) continue;

                    solid |= 1u << y;
                    gates[y] = gate;
                    cheeseThresholds[y] = CheeseThresholdByDepth[ramp];
                    pocketThresholds[y] = PocketThresholdByDepth[ramp];
                    if (!withShape && !tubes) continue;

                    var biome = (CaveBiome)caves!.Cells[idx];
                    if (biome is CaveBiome.DesertEcho or CaveBiome.JungleEcho) scalar |= 1u << y;
                    cheeseBoosts[y] = CaveShape.CheeseBoost(biome);
                    tunnelBoosts[y] = CaveShape.TunnelBoost(biome);
                }
                if (solid == 0) continue;

                if (!blended)
                {
                    BlendSlice(samples, slice, gz, fz, withShape, withDesert);
                    blended = true;
                }

                var row = gx * SliceRow;
                if (HasCaverns) scalar = solid;
                var carved = solid & ~scalar;
                if (carved != 0)
                    carved &= CavesOf(slice, row, fx, gates, cheeseThresholds, pocketThresholds, intensity, withShape,
                        cheeseBoosts, tunnelBoosts);
                for (; scalar != 0; scalar &= scalar - 1)
                {
                    var y = BitOperations.TrailingZeroCount(scalar);
                    var biome = caves is null ? CaveBiome.Plain : (CaveBiome)caves.Cells[Chunk.Idx(x, y, z)];
                    var depth = height - (worldY0 + y);
                    if (CellCarves(slice, row + y, fx, biome, Math.Min(depth, MaxRampDepth), gates[y], intensity,
                            worldX0 + x, worldY0 + y, worldZ0 + z, depth))
                        carved |= 1u << y;
                }

                for (; carved != 0; carved &= carved - 1)
                    blocks[Chunk.Idx(x, BitOperations.TrailingZeroCount(carved), z)] = BlockType.Air;
            }
        }
    }

    /// <summary>
    /// <see cref="CellCarves"/> for a whole block column in a world without deep caverns, the desert's and the jungle's
    /// tubes aside: bit y is set where the cell at slice row <paramref name="row"/> + y is cave. Every operation and its
    /// order is the scalar rule's, so each bit is its answer; the entries of a cell the caller masks out may hold anything.
    /// </summary>
    private static uint CavesOf(ReadOnlySpan<float> slice, int row, float fx, ReadOnlySpan<float> gates,
        ReadOnlySpan<float> cheeseThresholds, ReadOnlySpan<float> pocketThresholds, float intensity, bool withShape,
        ReadOnlySpan<float> cheeseBoosts, ReadOnlySpan<float> tunnelBoosts)
    {
        const float maskStart = WorldGenerationConfig.NarrowSpaghettiMaskStart;
        const float maskSpan = WorldGenerationConfig.NarrowSpaghettiMaskEnd - maskStart;
        var carved = 0u;
        for (var y = 0; y < Chunk.Size; y += Vector256<float>.Count)
        {
            var cell = row + y;
            var gate = Vector256.Create(gates[y..]);
            var closed = Vector256<float>.One - gate;
            // A plain cell's boosts are 0, which leave its thresholds and radii as they are
            var cheeseBoost = Vector256<float>.Zero;
            var tunnelScale = Vector256<float>.One;
            if (withShape)
            {
                var k = Vector256<float>.One + Vector256.Create(WorldGenerationConfig.CaveShapeScaleVariation)
                    * BlendColumn(slice, ChShapeScale, cell, fx);
                cheeseBoost = Vector256.Create(cheeseBoosts[y..]) * k * gate;
                tunnelScale += Vector256.Create(tunnelBoosts[y..]) * k;
            }
            var cheese = Vector256.GreaterThan(BlendColumn(slice, ChCheese, cell, fx),
                Vector256.Create(cheeseThresholds[y..]) - Vector256.Create(intensity) + closed - cheeseBoost);
            var pocket = Vector256.GreaterThan(BlendColumn(slice, ChPocket, cell, fx),
                Vector256.Create(pocketThresholds[y..]) + closed - Vector256.Create(intensity));

            var a = BlendColumn(slice, ChSpaghettiA, cell, fx);
            var b = BlendColumn(slice, ChSpaghettiB, cell, fx);
            var radius = gate * (Vector256.Create(WorldGenerationConfig.SpaghettiRadius)
                                 + Vector256.Create(WorldGenerationConfig.SpaghettiRadiusVariation) * BlendColumn(slice, ChThickness, cell, fx)
                                 + Vector256.Create(intensity * 0.5f)) * tunnelScale;
            var wide = Vector256.LessThan(a * a + b * b, radius * radius);

            // A mask of 0 leaves a radius of 0, which no tube is inside of
            var t = (BlendColumn(slice, ChNarrowMask, cell, fx) - Vector256.Create(maskStart)) / Vector256.Create(maskSpan);
            t = Vector256.Min(Vector256.Max(t, Vector256<float>.Zero), Vector256<float>.One);
            var narrowMask = t * t * (Vector256.Create(3f) - Vector256.Create(2f) * t);
            a = BlendColumn(slice, ChNarrowA, cell, fx);
            b = BlendColumn(slice, ChNarrowB, cell, fx);
            radius = gate * narrowMask * Vector256.Create(WorldGenerationConfig.NarrowSpaghettiRadius + intensity * 0.25f)
                * tunnelScale;
            var narrow = Vector256.LessThan(a * a + b * b, radius * radius);

            carved |= (cheese | pocket | wide | narrow).ExtractMostSignificantBits() << y;
        }
        return carved;
    }

    /// <summary>
    /// The point twin of <see cref="Carve"/>: whether carving the chunk that holds world cell (x, y, z) clears it, given
    /// that the terrain fill left it solid. <paramref name="column"/> is that cell's chunk column and
    /// <paramref name="li"/> its column index. The lattice corners are the very points the chunk samples (the
    /// lattice is aligned to world multiples of the stride), each read from the scalar noise the batch is bit for bit
    /// equal to, blended in the chunk's order (z, then y, then x), and the cell is decided by the chunk's own rule
    /// (<see cref="CellCarves"/>), so the answer is exactly the chunk's. The cave biome is <see cref="CaveBiomes.At"/>,
    /// which is what the chunk's map holds for the cell. Cheap where the carve cannot reach (above the column's top,
    /// or under the surface gate outside an entrance): no noise is read there.
    /// </summary>
    internal static bool CarvesAt(int x, int y, int z, ColumnData column, int li)
    {
        var height = column.CarveTop(li);
        var depth = height - y;
        if (depth < 0) return false;
        var ramp = Math.Min(depth, MaxRampDepth);
        var gate = MathF.Max(SurfaceFadeByDepth[ramp], column.EntranceWeight[li]) * BarrierFade(y);
        if (gate <= 0f) return false;

        var biome = WorldGenerationConfig.CaveBiomesEnabled
            ? CaveBiomes.At(x, y, z, column.Biomes[li], height)
            : CaveBiome.Plain;
        int lx = x & Chunk.SizeMask, ly = y & Chunk.SizeMask, lz = z & Chunk.SizeMask;
        var gx = lx / Stride;
        var cell = gx * SliceRow + ly;
        Span<float> slice = stackalloc float[Channels * SliceChannel];
        var corner = new LatticeCorner(x - lx + gx * Stride, y - ly + ly / Stride * Stride, z - lz + lz / Stride * Stride,
            ((ly % Stride) + 0.5f) * InvStride, ((lz % Stride) + 0.5f) * InvStride);
        corner.Fill(slice, Cheese, ChCheese, cell, 1f, WorldGenerationConfig.CheeseYScale);
        if (HasCaverns) corner.Fill(slice, Cavern, ChCavern, cell, 1f, WorldGenerationConfig.CavernYScale);
        corner.Fill(slice, Pocket, ChPocket, cell, 1f, WorldGenerationConfig.CavePocketYScale);
        corner.Fill(slice, Thickness, ChThickness, cell, 1f, 1f);
        corner.Fill(slice, NarrowMask, ChNarrowMask, cell, 1f, 1f);
        if (CaveShape.Shapes(biome)) corner.Fill(slice, ShapeScale, ChShapeScale, cell, 1f, 1f);
        corner.Fill(slice, SpaghettiA, ChSpaghettiA, cell, 1f, WorldGenerationConfig.SpaghettiYScale);
        corner.Fill(slice, SpaghettiB, ChSpaghettiB, cell, 1f, WorldGenerationConfig.SpaghettiYScale);
        corner.Fill(slice, NarrowA, ChNarrowA, cell, 1f, WorldGenerationConfig.SpaghettiYScale);
        corner.Fill(slice, NarrowB, ChNarrowB, cell, 1f, WorldGenerationConfig.SpaghettiYScale);
        if (biome == CaveBiome.DesertEcho)
        {
            corner.Fill(slice, SpaghettiA, ChDesertA, cell, WorldGenerationConfig.DesertTunnelXScale, WorldGenerationConfig.SpaghettiYScale);
            corner.Fill(slice, SpaghettiB, ChDesertB, cell, WorldGenerationConfig.DesertTunnelXScale, WorldGenerationConfig.SpaghettiYScale);
        }

        return CellCarves(slice, cell, ((lx % Stride) + 0.5f) * InvStride, biome, ramp, gate, column.CaveIntensity[li],
            x, y, z, depth);
    }

    /// <summary>
    /// The lattice cell round one point for <see cref="CarvesAt"/>: its lowest corner in world blocks and the point's y and
    /// z fractions. <see cref="Fill"/> writes a channel's two slice entries the point's x blend reads (lattice x and the
    /// next), each blended along z and then y from its four corners exactly as <see cref="BlendChannel"/> does. The
    /// coordinates scale like <see cref="SampleLattice"/>'s (an int corner to float, times the channel's scale; a scale
    /// of 1f is exact).
    /// </summary>
    private readonly record struct LatticeCorner(int X0, int Y0, int Z0, float Fy, float Fz)
    {
        public void Fill(Span<float> slice, OpenSimplex2Batch noise, int channel, int cell, float xScale, float yScale)
        {
            for (var step = 0; step <= 1; step++)
            {
                var x = (float)(X0 + step * Stride) * xScale;
                var y0 = (float)Y0 * yScale;
                var y1 = (float)(Y0 + Stride) * yScale;
                float z0 = Z0, z1 = Z0 + Stride;
                var s00 = noise.GetNoise(x, y0, z0);
                var lo = s00 + (noise.GetNoise(x, y0, z1) - s00) * Fz;
                var s10 = noise.GetNoise(x, y1, z0);
                var hi = s10 + (noise.GetNoise(x, y1, z1) - s10) * Fz;
                slice[channel * SliceChannel + cell + step * SliceRow] = lo + (hi - lo) * Fy;
            }
        }
    }

    /// <summary>
    /// Whether one solid cell under the surface gate is cave: the rule <see cref="CarveBlocks"/> and <see cref="CarvesAt"/>
    /// share. <paramref name="slice"/> holds the cell's channels at <paramref name="cell"/> (see <see cref="BlendX"/>).
    /// The cave biome's shape: a plain or echo cell keeps a boost of 0f and a scale of 1f, and subtracting 0f or
    /// multiplying by 1f is exact, so it carves bit for bit as before the biomes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CellCarves(ReadOnlySpan<float> slice, int cell, float fx, CaveBiome biome, int ramp, float gate,
        float intensity, int wx, int wy, int wz, int depth)
    {
        if (biome == CaveBiome.DesertEcho)
        {
            var a = BlendX(slice, ChDesertA, cell, fx);
            var b = BlendX(slice, ChDesertB, cell, fx);
            var radius = gate * WorldGenerationConfig.DesertTunnelRadius;
            return a * a + b * b < radius * radius || DesertCaves.InPocket(wx, wy, wz, depth, gate);
        }
        if (biome == CaveBiome.JungleEcho)
            return IsJungleTube(slice, cell, fx, gate, intensity);

        var cheeseBoost = 0f;
        var tunnelScale = 1f;
        var cavernBoost = 0f;
        if (CaveShape.Shapes(biome))
        {
            var k = 1f + WorldGenerationConfig.CaveShapeScaleVariation * BlendX(slice, ChShapeScale, cell, fx);
            cheeseBoost = CaveShape.CheeseBoost(biome) * k * gate;
            tunnelScale = 1f + CaveShape.TunnelBoost(biome) * k;
            cavernBoost = CaveShape.CavernBoost(biome) * k;
        }

        return IsCave(slice, cell, fx, ramp, gate, intensity, cheeseBoost, tunnelScale, cavernBoost);
    }

    // Fills the slice at lattice z gz, fraction fz, for every channel the lattice sampled
    private static void BlendSlice(float[] samples, Span<float> slice, int gz, float fz, bool withShape, bool withDesert)
    {
        for (var ch = 0; ch < Channels; ch++)
        {
            if (ch == ChShapeScale && !withShape || ch == ChCavern && !HasCaverns) continue;
            if (ch is ChDesertA or ChDesertB && !withDesert) continue;
            BlendChannel(samples.AsSpan(ch * GridCount, GridCount), slice.Slice(ch * SliceChannel, SliceChannel), gz, fz);
        }
    }

    private static void BlendChannel(ReadOnlySpan<float> s, Span<float> into, int gz, float fz)
    {
        Span<float> alongZ = stackalloc float[Grid];
        for (var gx = 0; gx < Grid; gx++)
        {
            for (var gy = 0; gy < Grid; gy++)
            {
                var b = gx * GridSq + gy * Grid + gz;
                alongZ[gy] = s[b] + (s[b + 1] - s[b]) * fz;
            }

            var row = into.Slice(gx * SliceRow, SliceRow);
            for (var y = 0; y < Chunk.Size; y++)
            {
                var gy = y / Stride;
                var fy = ((y % Stride) + 0.5f) * InvStride;
                row[y] = alongZ[gy] + (alongZ[gy + 1] - alongZ[gy]) * fy;
            }
        }
    }

    private static bool IsCave(ReadOnlySpan<float> slice, int cell, float fx, int ramp, float gate,
        float intensity, float cheeseBoost, float tunnelScale, float cavernBoost)
    {
        // Cheese rooms: threshold falls with depth so rooms grow; the gate term closes them near the surface
        var cheese = BlendX(slice, ChCheese, cell, fx);
        if (cheese > CheeseThresholdByDepth[ramp] - intensity + (1f - gate) - cheeseBoost)
            return true;

        // Smaller rooms bridge the size gap between a tunnel and the broad cheese regions.
        var pocket = BlendX(slice, ChPocket, cell, fx);
        if (pocket > PocketThresholdByDepth[ramp] + (1f - gate) - intensity)
            return true;

        // Wide spaghetti: inside the tube around the curve where both fields are zero
        var a = BlendX(slice, ChSpaghettiA, cell, fx);
        var b = BlendX(slice, ChSpaghettiB, cell, fx);
        var thick = BlendX(slice, ChThickness, cell, fx);
        var radius = gate * (WorldGenerationConfig.SpaghettiRadius + WorldGenerationConfig.SpaghettiRadiusVariation * thick + intensity * 0.5f)
                     * tunnelScale;
        if (a * a + b * b < radius * radius)
            return true;

        // Narrow spaghetti, only inside patches of the mask field
        var narrowMask = MathUtils.SmoothStep(
            WorldGenerationConfig.NarrowSpaghettiMaskStart,
            WorldGenerationConfig.NarrowSpaghettiMaskEnd,
            BlendX(slice, ChNarrowMask, cell, fx));
        if (narrowMask > 0f)
        {
            a = BlendX(slice, ChNarrowA, cell, fx);
            b = BlendX(slice, ChNarrowB, cell, fx);
            radius = gate * narrowMask * (WorldGenerationConfig.NarrowSpaghettiRadius + intensity * 0.25f) * tunnelScale;
            if (a * a + b * b < radius * radius)
                return true;
        }

        // Deep caverns: the depth ramp scales the field down so they cannot exist shallow
        var cavernScale = CavernScaleByDepth[ramp];
        if (cavernScale > 0f && HasCaverns)
        {
            var cavern = BlendX(slice, ChCavern, cell, fx);
            if (cavern * cavernScale > WorldGenerationConfig.CavernThreshold - intensity - cavernBoost)
                return true;
        }

        return false;
    }

    /// <summary>
    /// A jungle echo cell's carve: tubes and nothing else. The wide spaghetti pair at
    /// <see cref="WorldGenerationConfig.JungleTunnelRadius"/> (varied by the thickness field) and the narrow pair
    /// everywhere, unmasked, at <see cref="WorldGenerationConfig.JungleBranchRadius"/>; no cheese rooms, pockets or
    /// caverns. Reads only channels every chunk samples, so the lattice needs nothing extra.
    /// </summary>
    private static bool IsJungleTube(ReadOnlySpan<float> slice, int cell, float fx, float gate, float intensity)
    {
        var a = BlendX(slice, ChSpaghettiA, cell, fx);
        var b = BlendX(slice, ChSpaghettiB, cell, fx);
        var thick = BlendX(slice, ChThickness, cell, fx);
        var radius = gate * (WorldGenerationConfig.JungleTunnelRadius
                             + WorldGenerationConfig.JungleTunnelRadiusVariation * thick + intensity * 0.5f);
        if (a * a + b * b < radius * radius)
            return true;

        a = BlendX(slice, ChNarrowA, cell, fx);
        b = BlendX(slice, ChNarrowB, cell, fx);
        radius = gate * (WorldGenerationConfig.JungleBranchRadius + intensity * 0.25f);
        return a * a + b * b < radius * radius;
    }

    /// <summary>
    /// What the surface gate is multiplied by at world y: 1 in a Legacy world (exact, so it carves as before); in a Dynamic
    /// world it falls from 1 at <see cref="WorldGenerationConfig.CaveBarrierFadeTopY"/> to 0 at
    /// <see cref="WorldGenerationConfig.CaveBarrierFadeBottomY"/>, over the barrier, so the
    /// caves close up at heights the noise picks rather than on the barrier's plane.
    /// </summary>
    internal static float BarrierFade(int y) => WorldSeed.Profile != WorldGenProfile.Dynamic ? 1f
        : MathUtils.SmoothStep(WorldGenerationConfig.CaveBarrierFadeBottomY, WorldGenerationConfig.CaveBarrierFadeTopY, y);

    /// <summary>Intermediate rooms become more prevalent with cover, while remaining bounded noise pockets.</summary>
    internal static float PocketThreshold(float depth) => MathUtils.Lerp(
        WorldGenerationConfig.CavePocketThresholdShallow, WorldGenerationConfig.CavePocketThresholdDeep,
        MathUtils.SmoothStep(WorldGenerationConfig.CavePocketDepthStart, WorldGenerationConfig.CavePocketDepthEnd, depth));

    private static float[] Tabulate(Func<float, float> ramp)
    {
        var table = new float[MaxRampDepth + 1];
        for (var depth = 0; depth < table.Length; depth++)
            table[depth] = ramp(depth);
        return table;
    }

    /// <summary>
    /// The last step of a trilinear blend: one channel of the slice at a cell (gx * Size + y), blended between
    /// lattice x gx and gx + 1 at fraction fx.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float BlendX(ReadOnlySpan<float> slice, int channel, int cell, float fx)
    {
        var i = channel * SliceChannel + cell;
        var x0 = slice[i];
        return x0 + (slice[i + SliceRow] - x0) * fx;
    }

    /// <summary><see cref="BlendX"/> of the cells from <paramref name="cell"/> up, one a lane.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> BlendColumn(ReadOnlySpan<float> slice, int channel, int cell, float fx)
    {
        var i = channel * SliceChannel + cell;
        var x0 = Vector256.Create(slice[i..]);
        return x0 + (Vector256.Create(slice[(i + SliceRow)..]) - x0) * Vector256.Create(fx);
    }
}
