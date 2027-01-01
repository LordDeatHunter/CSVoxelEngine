using System;

namespace VoxelEngine.WorldGen.Funky;

/// <summary>
/// Stone drips under the funky terrain's overhangs: a hashed share of the underside cells (solid with air right
/// below) hang a short column of 1 to <see cref="FunkyTerrainConfig.DripMaxLength"/> cells, like the rock drips under
/// the old terrain's arches. A drip only hangs where the gap under it stays at least
/// <see cref="FunkyTerrainConfig.DripHeadroom"/> cells high, so it never closes a walk-under gap. Column-local and a
/// pure function of position and the seed; <see cref="FunkyTerrain.FillColumn"/> lays the drips as rock, since they
/// are the bottom of their run.
/// </summary>
internal static class FunkyDrips
{
    private const int Salt = 0x6D1F;

    /// <summary>The band <paramref name="bits"/> of the column at (<paramref name="worldX"/>,
    /// <paramref name="worldZ"/>) based at <paramref name="bandBase"/>, with its drips hung.</summary>
    internal static UInt128 Hang(UInt128 bits, int worldX, int bandBase, int worldZ)
    {
        // Undersides: solid cells with air right below (bit 0 always has solid under it)
        var undersides = bits & ~(bits << 1) & ~UInt128.One;
        var result = bits;
        while (undersides != UInt128.Zero)
        {
            var k = (int)UInt128.TrailingZeroCount(undersides);
            undersides &= undersides - UInt128.One;
            var h = SplitMix64.Hash(worldX ^ ((bandBase + k) * 0x9E37), worldZ, WorldGenerationConfig.Seed ^ Salt);
            if (SplitMix64.Unit(h, 0) >= FunkyTerrainConfig.DripChance) continue;

            // The gap under the underside: air cells from k - 1 down to the next solid cell
            var below = bits << (128 - k);
            var gap = (int)UInt128.LeadingZeroCount(below);
            var length = 1 + (int)(SplitMix64.Unit(h, 1) * FunkyTerrainConfig.DripMaxLength);
            if (gap - length < FunkyTerrainConfig.DripHeadroom) continue;
            for (var d = 1; d <= length; d++) result |= UInt128.One << (k - d);
        }
        return result;
    }
}
