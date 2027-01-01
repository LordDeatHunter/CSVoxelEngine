using System;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>Uneven strips along a line: what splits a rock face into buttresses, columns and flutes, and a crown into
/// blocks. A pure function of the place and the hash.</summary>
internal static class RockStrips
{
    // How far an edge may lie off its even place, in strip widths; under a half, so edges never cross
    private const float EdgeJitter = 0.34f;

    /// <summary>The hash of the strip place <paramref name="s"/> lies in, strips being about <paramref name="width"/>
    /// wide, and how far its nearest edge is.</summary>
    internal static ulong At(float s, float width, ulong hash, out float edge)
    {
        var k = (int)MathF.Floor(s / width);
        if (s < EdgeOf(k, width, hash)) k--;
        else if (s >= EdgeOf(k + 1, width, hash)) k++;
        edge = MathF.Min(s - EdgeOf(k, width, hash), EdgeOf(k + 1, width, hash) - s);
        return Hash(k, hash);
    }

    private static float EdgeOf(int k, float width, ulong hash) =>
        (k + EdgeJitter * 2f * (SplitMix64.Unit(Hash(k, hash), 7) - 0.5f)) * width;

    private static ulong Hash(int k, ulong hash) => SplitMix64.Mix(hash + (ulong)k * 0x9E3779B97F4A7C15UL);
}
