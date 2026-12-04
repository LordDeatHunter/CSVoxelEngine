using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen;

/// <summary>
/// 3D-noise caves: "cheese" rooms where a low-frequency field is high, "spaghetti" tunnels along
/// the curves where two fields are both near zero (a wide and a narrow variant), and rare flat
/// caverns deep down. Every field is sampled on a coarse lattice per chunk and trilinearly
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
    public static void Carve(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0,
        CaveBiomeMap? caves = null)
    {
        var samples = ArrayPool<float>.Shared.Rent(Channels * GridCount);
        try
        {
            SampleLattice(samples, worldX0, worldY0, worldZ0, withShape: caves is not null && caves.AnySubBiome,
                withDesert: caves is not null && caves.Has(CaveBiome.DesertEcho));
            CarveBlocks(blocks, column, worldX0, worldY0, worldZ0, samples, caves);
        }
        finally
        {
            ArrayPool<float>.Shared.Return(samples);
        }
    }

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
        Sample(Cavern, xs, ScaleInto(scaled, ys, WorldGenerationConfig.CavernYScale), zs, samples, ChCavern);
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

    private static void CarveBlocks(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0, float[] samples,
        CaveBiomeMap? caves)
    {
        for (var x = 0; x < Chunk.Size; x++)
        {
            var gx = x / Stride;
            var fx = ((x % Stride) + 0.5f) * InvStride;

            for (var z = 0; z < Chunk.Size; z++)
            {
                var col = (x << Chunk.SizeShift) | z;
                var height = column.Heights[col];
                var entrance = column.EntranceWeight[col];
                var intensity = column.CaveIntensity[col];

                var gz = z / Stride;
                var fz = ((z % Stride) + 0.5f) * InvStride;

                for (var y = 0; y < Chunk.Size; y++)
                {
                    var depth = height - (worldY0 + y);
                    if (depth < 0) break; // above the surface: already air

                    var idx = Chunk.Idx(x, y, z);
                    if (blocks[idx] == BlockType.Air) continue;

                    // Surface gate: caves close up near the surface unless this is an entrance zone
                    var gate = MathF.Max(
                        MathUtils.SmoothStep(WorldGenerationConfig.CaveSurfaceFadeStart, WorldGenerationConfig.CaveSurfaceFadeEnd, depth),
                        entrance);
                    if (gate <= 0f) continue;

                    var gy = y / Stride;
                    var fy = ((y % Stride) + 0.5f) * InvStride;
                    var g = gx * GridSq + gy * Grid + gz;

                    // The cave biome's shape: a plain or echo cell keeps a boost of 0f and a scale of 1f, and
                    // subtracting 0f or multiplying by 1f is exact, so it carves bit for bit as before
                    var cheeseBoost = 0f;
                    var tunnelScale = 1f;
                    var cavernBoost = 0f;
                    var biome = caves is null ? CaveBiome.Plain : (CaveBiome)caves.Cells[idx];
                    if (biome == CaveBiome.DesertEcho)
                    {
                        var a = Trilinear(samples, ChDesertA * GridCount + g, fx, fy, fz);
                        var b = Trilinear(samples, ChDesertB * GridCount + g, fx, fy, fz);
                        var radius = gate * WorldGenerationConfig.DesertTunnelRadius;
                        if (a * a + b * b < radius * radius
                            || DesertCaves.InPocket(worldX0 + x, worldY0 + y, worldZ0 + z, depth, gate))
                            blocks[idx] = BlockType.Air;
                        continue;
                    }
                    if (biome == CaveBiome.JungleEcho)
                    {
                        if (IsJungleTube(samples, g, fx, fy, fz, gate, intensity))
                            blocks[idx] = BlockType.Air;
                        continue;
                    }
                    if (CaveShape.Shapes(biome))
                    {
                        var k = 1f + WorldGenerationConfig.CaveShapeScaleVariation
                            * Trilinear(samples, ChShapeScale * GridCount + g, fx, fy, fz);
                        cheeseBoost = CaveShape.CheeseBoost(biome) * k * gate;
                        tunnelScale = 1f + CaveShape.TunnelBoost(biome) * k;
                        cavernBoost = CaveShape.CavernBoost(biome) * k;
                    }

                    if (IsCave(samples, g, fx, fy, fz, depth, gate, intensity, cheeseBoost, tunnelScale, cavernBoost))
                        blocks[idx] = BlockType.Air;
                }
            }
        }
    }

    private static bool IsCave(float[] samples, int g, float fx, float fy, float fz, float depth, float gate,
        float intensity, float cheeseBoost, float tunnelScale, float cavernBoost)
    {
        // Cheese rooms: threshold falls with depth so rooms grow; the gate term closes them near the surface
        var cheese = Trilinear(samples, ChCheese * GridCount + g, fx, fy, fz);
        var cheeseThreshold = MathUtils.Lerp(
            WorldGenerationConfig.CheeseThresholdShallow,
            WorldGenerationConfig.CheeseThresholdDeep,
            MathUtils.SmoothStep(WorldGenerationConfig.CheeseDepthStart, WorldGenerationConfig.CheeseDepthEnd, depth));
        if (cheese > cheeseThreshold - intensity + (1f - gate) - cheeseBoost)
            return true;

        // Smaller rooms bridge the size gap between a tunnel and the broad cheese regions.
        var pocket = Trilinear(samples, ChPocket * GridCount + g, fx, fy, fz);
        if (pocket > PocketThreshold(depth) + (1f - gate) - intensity)
            return true;

        // Wide spaghetti: inside the tube around the curve where both fields are zero
        var a = Trilinear(samples, ChSpaghettiA * GridCount + g, fx, fy, fz);
        var b = Trilinear(samples, ChSpaghettiB * GridCount + g, fx, fy, fz);
        var thick = Trilinear(samples, ChThickness * GridCount + g, fx, fy, fz);
        var radius = gate * (WorldGenerationConfig.SpaghettiRadius + WorldGenerationConfig.SpaghettiRadiusVariation * thick + intensity * 0.5f)
                     * tunnelScale;
        if (a * a + b * b < radius * radius)
            return true;

        // Narrow spaghetti, only inside patches of the mask field
        var narrowMask = MathUtils.SmoothStep(
            WorldGenerationConfig.NarrowSpaghettiMaskStart,
            WorldGenerationConfig.NarrowSpaghettiMaskEnd,
            Trilinear(samples, ChNarrowMask * GridCount + g, fx, fy, fz));
        if (narrowMask > 0f)
        {
            a = Trilinear(samples, ChNarrowA * GridCount + g, fx, fy, fz);
            b = Trilinear(samples, ChNarrowB * GridCount + g, fx, fy, fz);
            radius = gate * narrowMask * (WorldGenerationConfig.NarrowSpaghettiRadius + intensity * 0.25f) * tunnelScale;
            if (a * a + b * b < radius * radius)
                return true;
        }

        // Deep caverns: the depth ramp scales the field down so they cannot exist shallow
        var cavernScale = MathUtils.SmoothStep(WorldGenerationConfig.CavernDepthStart, WorldGenerationConfig.CavernDepthEnd, depth);
        if (cavernScale > 0f)
        {
            var cavern = Trilinear(samples, ChCavern * GridCount + g, fx, fy, fz);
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
    private static bool IsJungleTube(float[] samples, int g, float fx, float fy, float fz, float gate, float intensity)
    {
        var a = Trilinear(samples, ChSpaghettiA * GridCount + g, fx, fy, fz);
        var b = Trilinear(samples, ChSpaghettiB * GridCount + g, fx, fy, fz);
        var thick = Trilinear(samples, ChThickness * GridCount + g, fx, fy, fz);
        var radius = gate * (WorldGenerationConfig.JungleTunnelRadius
                             + WorldGenerationConfig.JungleTunnelRadiusVariation * thick + intensity * 0.5f);
        if (a * a + b * b < radius * radius)
            return true;

        a = Trilinear(samples, ChNarrowA * GridCount + g, fx, fy, fz);
        b = Trilinear(samples, ChNarrowB * GridCount + g, fx, fy, fz);
        radius = gate * (WorldGenerationConfig.JungleBranchRadius + intensity * 0.25f);
        return a * a + b * b < radius * radius;
    }

    /// <summary>Intermediate rooms become more prevalent with cover, while remaining bounded noise pockets.</summary>
    internal static float PocketThreshold(float depth) => MathUtils.Lerp(
        WorldGenerationConfig.CavePocketThresholdShallow, WorldGenerationConfig.CavePocketThresholdDeep,
        MathUtils.SmoothStep(WorldGenerationConfig.CavePocketDepthStart, WorldGenerationConfig.CavePocketDepthEnd, depth));

    /// <summary>Interpolates one channel at fractional lattice offset (fx, fy, fz) from lattice index base.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Trilinear(float[] s, int b, float fx, float fy, float fz)
    {
        var x0y0 = s[b] + (s[b + 1] - s[b]) * fz;
        var x0y1 = s[b + Grid] + (s[b + Grid + 1] - s[b + Grid]) * fz;
        var x1y0 = s[b + GridSq] + (s[b + GridSq + 1] - s[b + GridSq]) * fz;
        var x1y1 = s[b + GridSq + Grid] + (s[b + GridSq + Grid + 1] - s[b + GridSq + Grid]) * fz;

        var x0 = x0y0 + (x0y1 - x0y0) * fy;
        var x1 = x1y0 + (x1y1 - x1y0) * fy;
        return x0 + (x1 - x0) * fx;
    }
}
