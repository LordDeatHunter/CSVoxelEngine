using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// The blocks of the dry towers: a wall's main rock crossed by thin level beds, dark in its cracks and in upright stains, and
/// the loose mix of its scree, laid in streaks down the slope, or where the tones lie far apart one ground with rubble run
/// out over it. A pure function of the cell, the group's
/// <see cref="DryTowerRock"/> and the seed.
/// </summary>
internal static class DryTowerPaint
{
    private const int BedSalt = 0x44545031; // "DTP1"
    private const int WarpSalt = 0x44545032; // "DTP2"
    private const int StainSalt = 0x44545033; // "DTP3"
    private const int ScreeSalt = 0x44545034; // "DTP4"
    private const int BreakSalt = 0x44545035; // "DTP5"

    private const float WarpSpacing = 26f;
    private const float WarpBlocks = 2.2f;
    private const float BedSpacing = 9f;
    private const float StainSpacing = 3.4f;
    private const float ScreeSpacing = 3.2f;
    private const float RubbleSpacing = 8f;
    private const float RubbleGrain = 0.05f;

    // Main: the wall; Dark: its cracks and stains; Bed: the thin level beds, Accent: a rarer one; Loose: the scree's shares,
    // or with Rubble only its ground and its rubble, in large patches
    private sealed record Mix(ushort Main, ushort Dark, ushort Bed, ushort Accent, int BedRows, float BedShare, float BedRun, float StainShare,
        ushort[] Loose, bool Rubble = false);

    private static readonly Mix[] Mixes = BuildMixes();

    /// <summary>The block of a tower's or a boulder's cell.</summary>
    internal static ushort Rock(DryTowerRock rock, int x, int y, int z, bool cracked)
    {
        var mix = Mixes[(int)rock];
        if (cracked) return mix.Dark;
        var warp = (ValueLattice.Sample(x, 0f, z, WarpSpacing, WarpSalt) - 0.5f) * 2f * WarpBlocks;
        var bed = SplitMix64.Hash((int)MathF.Floor((y + warp) / mix.BedRows), BedSalt, WorldGenerationConfig.Seed);
        var roll = SplitMix64.Unit(bed, 0);
        // A bed runs level for a stretch and breaks off
        if (roll < mix.BedShare && ValueLattice.Sample(x, y * 0.4f, z, BedSpacing, BreakSalt) < mix.BedRun)
            return SplitMix64.Unit(bed, 1) < 0.3f ? mix.Accent : mix.Bed;
        // Stretched along the height, so a stain runs down the face
        return ValueLattice.Sample(x, y * 0.13f, z, StainSpacing, StainSalt) > 1f - mix.StainShare ? mix.Dark : mix.Main;
    }

    /// <summary>The block of a scree cell, <paramref name="down"/> blocks from the towers' feet and
    /// <paramref name="across"/> blocks round them, <paramref name="debris"/> the share of fallen rock there.</summary>
    internal static ushort Scree(DryTowerRock rock, int x, int y, int z, float down, float across, float debris)
    {
        var loose = Mixes[(int)rock].Loose;
        if (Mixes[(int)rock].Rubble)
        {
            // Long down the slope; the grain frays a patch's edge by a block and never reaches into its middle
            var run = ValueLattice.Sample(down * 0.3f, 0f, across, RubbleSpacing, ScreeSalt);
            var fray = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ ScreeSalt), 0) - 0.5f;
            return loose[run + debris * DryTowerConfig.DebrisWeight + fray * RubbleGrain > DryTowerConfig.RubbleLine ? 1 : 0];
        }
        var streak = ValueLattice.Sample(down * 0.22f, 0f, across, ScreeSpacing, ScreeSalt);
        var grain = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ ScreeSalt ^ (y * 0x632BE5AB)), 0);
        // The streaks sort the mix, the grain breaks them up
        var place = Math.Clamp(0.5f + (streak - 0.5f) * 1.25f + (grain - 0.5f) * 0.55f, 0f, 0.999f);
        return loose[(int)(place * loose.Length)];
    }

    private static Mix[] BuildMixes()
    {
        ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
        var limestone = Id("limestone");
        var paleGravel = Id("pale_gravel");
        var cobble = Id("cobblestone");
        var stone = TerrainGenerator.RockBlock;
        var sandstone = TerrainGenerator.SandstoneBlock;
        var cream = Id("cream_sandstone");
        var orange = Id("orange_sandstone");
        var red = Id("red_sandstone");
        var darkRed = Id("dark_red_sandstone");
        var redCobble = Id("cobbled_red_sandstone");
        var sandCobble = Id("cobbled_sandstone");
        var sand = TerrainGenerator.SandBlock;
        var redSand = TerrainGenerator.RedSandBlock;
        // In DryTowerRock's order
        return
        [
            new Mix(limestone, stone, stone, cobble, 1, 0.16f, 0.5f, 0.2f,
                [cobble, paleGravel, paleGravel, paleGravel, limestone, paleGravel, limestone, limestone]),
            new Mix(limestone, stone, sandstone, cream, 2, 0.3f, 0.6f, 0.16f,
                [paleGravel, limestone], Rubble: true),
            new Mix(red, darkRed, orange, cream, 2, 0.34f, 0.66f, 0.18f,
                [redCobble, redSand, redSand, redSand, redSand, orange, redCobble, redSand]),
            new Mix(sandstone, sandCobble, cream, orange, 2, 0.32f, 0.64f, 0.12f,
                [sand, sandCobble], Rubble: true),
        ];
    }
}
