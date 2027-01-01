using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Sky.Ground;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// What the floor of a sky island's cave is dressed in (<see cref="SkyCover.Of"/> asks here for it): bare skystone with patches
/// of what made the cave, rubble in a fissure, smooth stone in a wind tube, pale gravel in a cavern, ice and frost stone in the
/// frost highland; turf where daylight reaches in; glowing moss with mushrooms and ferns on it in the dark, and sapphire
/// where the crystals are. A pure function of the column and the cave.
/// </summary>
internal static class SkyCaveFloor
{
    private const ulong PlantSalt = 0x534B4346UL, CrystalSalt = 0x534B4343UL;

    private static readonly ushort GlowMoss = ContentRegistry.RequireBlock("glow_moss").Id;
    private static readonly ushort GlowMushroom = ContentRegistry.RequireBlock("glow_mushroom").Id;
    private static readonly ushort GlowFern = ContentRegistry.RequireBlock("glow_fern").Id;
    private static readonly ushort FrostFern = ContentRegistry.RequireBlock("frost_fern").Id;
    private static readonly ushort Fern = ContentRegistry.RequireBlock("fern").Id;
    private static readonly ushort Grass = ContentRegistry.RequireBlock("tall_grass").Id;
    private static readonly ushort Turf = ContentRegistry.RequireBlock("sky_grass").Id;
    private static readonly ushort Gravel = ContentRegistry.RequireBlock("pale_gravel").Id;
    private static readonly ushort Weathered = ContentRegistry.RequireBlock("weathered_skystone").Id;
    private static readonly ushort Rubble = ContentRegistry.RequireBlock("cobbled_skystone").Id;
    private static readonly ushort Ice = ContentRegistry.RequireBlock("ice").Id;
    private static readonly ushort FrostStone = ContentRegistry.RequireBlock("frost_stone").Id;

    /// <summary>The block a cave's crystals are.</summary>
    internal static readonly ushort Sapphire = ContentRegistry.RequireBlock("sapphire_crystal").Id;

    /// <summary>The dress of a cave's floor column, from the <paramref name="dress"/> its palette gives it.</summary>
    internal static SkyDress Dress(SkyCaves caves, SkyBiome biome, int x, int z, int top, int water, in SkyDress dress)
    {
        var frost = biome == SkyBiome.FrostHighland;
        var bare = dress with { Top = dress.Core, SoilDepth = 0, Plant = BlockType.Air, PlantTop = BlockType.Air };
        if (water > top) return bare with { Top = frost ? FrostStone : Gravel };

        // One noise for the patches, a place of its own in it for every level
        float px = x * 5f + top * 0.7f, pz = z * 5f - top * 0.9f;
        var roll = SplitMix64.Unit(SkyBiomes.Hash(x, z, PlantSalt ^ (ulong)top), 0);
        var light = caves.ToDaylight(x, top, z) + 4f * SkyIslands.OutlineNoise.GetNoise(px, pz);
        if (light < SkyCaveConfig.DaylightBlocks)
        {
            var green = frost ? FrostFern : (roll * 40f) % 1f < 0.5f ? Fern : Grass;
            // Trodden thin toward the dark
            return roll < 0.3f * (1f - light / SkyCaveConfig.DaylightBlocks) + 0.08f ? dress with { Top = Turf, Plant = green } : dress with { Top = Turf };
        }

        var crystal = SplitMix64.Unit(SkyBiomes.Hash(x, z, CrystalSalt ^ (ulong)top), 0);
        var pocket = caves.ChamberAt(x, top, z)?.Kind == SkyCaveKind.CrystalPocket;
        if (crystal < (pocket ? SkyCaveConfig.PocketCrystalShare : frost ? SkyCaveConfig.FrostCrystalShare : 0f)) return bare with { Top = Sapphire };

        if (SkyIslands.OutlineNoise.GetNoise(px + 911f, pz - 377f) > 0.42f)
        {
            if (roll < 0.35f) return bare with { Top = GlowMoss };
            return roll < 0.55f ? bare with { Plant = roll < 0.45f ? GlowMushroom : GlowFern } : bare;
        }

        if (roll > 0.992f) return bare with { Plant = GlowMushroom };
        var patch = SkyIslands.OutlineNoise.GetNoise(px * 1.4f - 503f, pz * 1.4f + 129f);
        if (patch < 0.18f + 0.3f * (roll - 0.5f)) return bare;
        return bare with { Top = frost ? patch > 0.45f ? Ice : FrostStone : PatchOf(caves.Kind) };
    }

    private static ushort PatchOf(SkyCaveKind kind) => kind switch
    {
        SkyCaveKind.Fissure => Rubble,
        SkyCaveKind.Cavern => Gravel,
        _ => Weathered,
    };
}
