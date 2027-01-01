using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Hell;

/// <summary>
/// Hell's halls: regions a few hundred blocks across where the caverns open far wider and longer than elsewhere,
/// so large structures (the basalt ruins) have room to stand. A low-frequency 3D noise (seed offset 224) is sampled at
/// each layer's mid row on a world-aligned 2D lattice every <see cref="WorldGenerationConfig.HellHallLatticeStride"/>
/// blocks and blended bilinearly per column (<see cref="HellBiomes.Bilerp"/>); past
/// <see cref="WorldGenerationConfig.HellHallStartValue"/> it ramps smoothly up to
/// <see cref="WorldGenerationConfig.HellHallMaxBias"/> at <see cref="WorldGenerationConfig.HellHallCoreValue"/>, and
/// <see cref="HellGenerator"/> subtracts that bias from the cavern threshold. Outside a hall the bias is exactly 0, so
/// every cavern there is what it was before halls existed, and inside one a cell only ever opens, never closes.
/// A pure function of (x, layer, z) and the seed.
/// </summary>
public static class HellHalls
{
    internal const int Stride = WorldGenerationConfig.HellHallLatticeStride;

    private static FastNoiseLite HallNoise;

    static HellHalls() => Reseed();

    /// <summary>Builds the noise from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed() =>
        HallNoise = TerrainGenerator.MakeNoise(224, WorldGenerationConfig.HellHallFrequency);

    /// <summary>The hall noise at lattice point (x, z) of <paramref name="layer"/>.</summary>
    internal static float Sample(int x, int layer, int z) => HallNoise.GetNoise(x, HellBiomes.MidRow(layer), z);

    /// <summary>The blended hall value of column (x, z) in <paramref name="layer"/>.</summary>
    public static float ValueAt(int x, int layer, int z)
    {
        var bx = x & ~(Stride - 1);
        var bz = z & ~(Stride - 1);
        return HellBiomes.Bilerp(Sample(bx, layer, bz), Sample(bx, layer, bz + Stride),
            Sample(bx + Stride, layer, bz), Sample(bx + Stride, layer, bz + Stride), x, z, Stride);
    }

    /// <summary>Whether column (x, z) of <paramref name="layer"/> lies in a hall's fully open core.</summary>
    public static bool InCore(int x, int layer, int z) => ValueAt(x, layer, z) >= WorldGenerationConfig.HellHallCoreValue;

    /// <summary>How much column (x, z) of <paramref name="layer"/> lowers the cavern threshold: 0 outside a hall.</summary>
    public static float BiasAt(int x, int layer, int z) => BiasOf(ValueAt(x, layer, z));

    /// <summary><see cref="BiasAt"/> with the four lattice samples read through <paramref name="samples"/>. The keys
    /// use the row <c>layer + 1</c>, a positive row that no cavern lattice sample (all in hell, below zero) shares.</summary>
    internal static float BiasAt(int x, int layer, int z, Dictionary<long, float> samples)
    {
        var bx = x & ~(Stride - 1);
        var bz = z & ~(Stride - 1);
        return BiasOf(HellBiomes.Bilerp(Cached(samples, bx, layer, bz), Cached(samples, bx, layer, bz + Stride),
            Cached(samples, bx + Stride, layer, bz), Cached(samples, bx + Stride, layer, bz + Stride), x, z, Stride));
    }

    /// <summary>The bias a hall value gives: 0 up to the start value, a smoothstep up to the full bias at the core.</summary>
    internal static float BiasOf(float value)
    {
        const float start = WorldGenerationConfig.HellHallStartValue;
        const float core = WorldGenerationConfig.HellHallCoreValue;
        if (value <= start) return 0f;
        var t = MathF.Min(1f, (value - start) / (core - start));
        return WorldGenerationConfig.HellHallMaxBias * t * t * (3f - 2f * t);
    }

    private static float Cached(Dictionary<long, float> samples, int x, int layer, int z)
    {
        var key = CellKey.Pack(x, layer + 1, z);
        if (samples.TryGetValue(key, out var value)) return value;
        value = Sample(x, layer, z);
        samples[key] = value;
        return value;
    }
}
