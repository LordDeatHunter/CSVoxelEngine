using System;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// The ground of the biome of balancing stones: pale gravel raked in straight lines, one direction an island, and in rings
/// round every stone (<see cref="BalancingStones"/>). Nobody tends it: a noise of neglect (seed offset 245) has washed the
/// lines out in places and given others back to the turf, and turf holds the lip of every drop. A line runs one of four
/// ways (<see cref="Raked"/>), and its grooves meet at the block edges. A pure function of the column and the seed.
/// </summary>
internal static class SkyGravel
{
    private static readonly ushort Gravel = ContentRegistry.RequireBlock("pale_gravel").Id;

    /// <summary>The raked gravel by the way its lines run: along x, along x and z, along z, and along x against z, an eighth
    /// of a turn apart.</summary>
    internal static readonly ushort[] Raked =
    [
        ContentRegistry.RequireBlock("raked_gravel").Id, ContentRegistry.RequireBlock("raked_gravel_falling").Id,
        ContentRegistry.RequireBlock("raked_gravel_across").Id, ContentRegistry.RequireBlock("raked_gravel_rising").Id,
    ];

    private static readonly ushort Turf = ContentRegistry.RequireBlock("sky_grass").Id;
    private static readonly ushort TurfSoil = ContentRegistry.RequireBlock("skysoil").Id;

    private static FastNoiseLite _neglect = null!;

    static SkyGravel() => Reseed();

    /// <summary>Builds the noise from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed() => _neglect = TerrainGenerator.MakeNoise(245, SkyGroundConfig.NeglectFrequency);

    /// <summary>Lays the gravel of column (x, z) into <paramref name="dress"/>; true where turf has taken it, whose rock and
    /// plants are then the meadow's own rule.</summary>
    internal static bool TryDress(in SkyIsland island, int x, int z, int top, SkySlope slope, ref SkyDress dress)
    {
        var neglect = _neglect.GetNoise(x, z);
        var stone = BalancingStones.NearestTo(x, z, top, out var distance);
        var ringed = stone != null && distance < stone.Foot + SkyGroundConfig.RingBlocks;
        if (slope.Drop >= SkyGroundConfig.RockDrop || (!ringed && (neglect > SkyGroundConfig.TurfNeglect
                || Fall(island, x, z, top) + neglect * SkyGroundConfig.GravelFray > SkyGroundConfig.GravelFall)))
        {
            dress = dress with { Top = Turf, Soil = TurfSoil };
            return true;
        }

        var washed = neglect > SkyGroundConfig.WashedNeglect || (ringed && distance < stone!.Foot);
        dress = dress with { Top = washed ? Gravel : ringed ? Raked[RingWay(x - stone!.X, z - stone.Z)] : Raked[WayOf(island)] };
        return false;
    }

    // How far the ground falls across a few blocks round column (x, z), along both axes: gravel lies in the level places, the
    // turf holds the knolls between them and the rims
    private static int Fall(in SkyIsland island, int x, int z, int top)
    {
        const int Span = SkyGroundConfig.GravelSpan;
        return Math.Abs(SkySlope.StepTo(island, x + Span, z, top) - SkySlope.StepTo(island, x - Span, z, top))
               + Math.Abs(SkySlope.StepTo(island, x, z + Span, top) - SkySlope.StepTo(island, x, z - Span, top));
    }

    /// <summary>The way a ring's line runs at (<paramref name="dx"/>, <paramref name="dz"/>) from its middle: across the
    /// line from there to the middle, to the nearest eighth of a turn.</summary>
    internal static int RingWay(int dx, int dz) => (int)MathF.Round(MathF.Atan2(dx, -dz) / (MathF.PI / 4f)) & 3;

    // The way an island's straight lines run: its own, a landmass one for all of it
    private static int WayOf(in SkyIsland island) =>
        (int)(SplitMix64.Hash((int)MathF.Floor(island.CenterX), (int)MathF.Floor(island.CenterZ), WorldGenerationConfig.Seed) >> 20) & 3;
}
