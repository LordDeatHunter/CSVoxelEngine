using System;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// The room one design needs before it has a place: half its floor toward the way down (<see cref="HalfU"/>) and across it
/// (<see cref="HalfV"/>), the rows of air it wants over the floor, and the lane across it the way comes in on.
/// </summary>
internal readonly record struct HangingMeasure(int HalfU, int HalfV, int Clear, int WayV)
{
    /// <summary>The rows a roof takes over its floor, the air over its ridge included.</summary>
    private const int RoofedClear = 9;

    /// <summary>The measure of <paramref name="style"/> for a platform rolled from <paramref name="hash"/>.</summary>
    internal static HangingMeasure Of(HangingStyle style, ulong hash)
    {
        var clear = HangingPlatformConfig.MinClear + Pick(hash, 1, HangingPlatformConfig.ClearRoll + 1);
        int a = Pick(hash, 2, 3), b = Pick(hash, 3, 3);
        return style switch
        {
            HangingStyle.PlankDeck => Laned(2 + a, 2 + b, clear, hash),
            HangingStyle.Terrace => Laned(3 + a, 3 + b, clear, hash),
            HangingStyle.TeaPavilion or HangingStyle.Hut => Laned(5, 4, Math.Max(clear, RoofedClear), hash),
            HangingStyle.Tiers => new HangingMeasure(6, 3, clear, TiersSide(hash) * Pick(hash, 4, 3)),
            HangingStyle.Dais => new HangingMeasure(3 + a, 3 + a, clear, 0),
            HangingStyle.Mooring => Laned(2, 4 + a / 2, Math.Max(clear, HangingPlatformConfig.MinClear + 1), hash),
            HangingStyle.Broken => Laned(3 + a / 2, 3 + b / 2, clear, hash),
            HangingStyle.WaystoneTerrace => OfTerrace(hash),
            _ => new HangingMeasure(1, 1 + a / 2, clear, 0),
        };
    }

    // The way comes in beside the shrine, clear of the corner post; the broad shrine wants a wider deck
    private static HangingMeasure OfTerrace(ulong hash)
    {
        var broad = TerraceShrine.IsBroad(hash);
        int halfU = broad ? 7 : 6 + Pick(hash, 2, 2), halfV = broad ? 9 + Pick(hash, 3, 2) : 8 + Pick(hash, 3, 3);
        return new HangingMeasure(halfU, halfV, TerraceShrine.Rows, (Pick(hash, 4, 2) == 0 ? 1 : -1) * (halfV - 3));
    }

    /// <summary>The side of its middle the upper deck of the tiers lies on, 1 or -1.</summary>
    internal static int TiersSide(ulong hash) => Pick(hash, 5, 2) == 0 ? 1 : -1;

    // The way in on any lane between the corner posts
    private static HangingMeasure Laned(int halfU, int halfV, int clear, ulong hash) =>
        new(halfU, halfV, clear, Pick(hash, 4, 2 * halfV - 1) - (halfV - 1));

    private static int Pick(ulong hash, int salt, int of) => Math.Min(of - 1, (int)(SplitMix64.Unit(hash, salt) * of));
}
