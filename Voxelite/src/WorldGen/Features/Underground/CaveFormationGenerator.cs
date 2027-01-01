using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Cave formations: rock points hanging from cave ceilings and rising from cave floors, each part a block of the
/// <c>cave_formations</c> family made for every rock (<see cref="Family"/>). A Legacy world gives sandstone and frost
/// stone their own and every other host stone's; a Dynamic world gives every chain the rock of its root
/// (<see cref="CaveFormationRocks"/>). A Legacy world decides them per cell from
/// a pure hash of (cell, seed): a ceiling cell (air under solid rock) takes a one-cell stalactite, a floor cell (air
/// over solid rock) a stalagmite, both at least <see cref="WorldFeatureConfig.CaveFormationMinDepth"/> under the
/// column's height, and a stalactite drips a stalagmite onto the floor of its own column. A Dynamic world grows them
/// one to <see cref="CaveLifeConfig.FormationMaxLength"/> cells long, in clusters, sized to the room, now and then
/// meeting as a column (<see cref="CaveFormationChains"/>). Every part carries needsSupport (above or below) and
/// holds the next part of its chain, so mining the rock or a part pops what hung from or stood on it; the far LOD
/// shows none.
/// </summary>
public static class CaveFormationGenerator
{
    private const ulong StalactiteStream = 0x9E3779B97F4A7C15UL;
    private const ulong StalagmiteStream = unchecked(StalactiteStream * 2);

    /// <summary>The cave formation family (<c>block_families/cave_formations.json</c>): every rock's parts.</summary>
    public static readonly BlockFamily Family;

    /// <summary>The plain stone tips: the one-cell formations, and a Legacy world's fallback over any other rock.</summary>
    public static readonly ushort StalactiteBlock;
    public static readonly ushort StalagmiteBlock;

    // Rock id -> its six parts: the hanging tip, middle and base, then the standing ones (FormationPart order)
    private static readonly Dictionary<ushort, ushort[]> PartsByRock = new();

    // The rocks a Legacy world gives formations of their own; every other host takes stone's, as it always did
    private static readonly HashSet<ushort> LegacyRocks;
    private static readonly ushort Stone;

    static CaveFormationGenerator()
    {
        Family = ContentRegistry.BlockFamilies.TryGetValue("cave_formations", out var family)
            ? family
            : throw new InvalidOperationException("No block family 'cave_formations' is loaded.");
        foreach (var rock in Family.Rocks)
        {
            var parts = new ushort[6];
            for (var p = 0; p < 3; p++)
            {
                parts[p] = Require(rock, "stalactite" + Suffix((FormationPart)p));
                parts[3 + p] = Require(rock, "stalagmite" + Suffix((FormationPart)p));
            }
            PartsByRock[rock] = parts;
        }
        Stone = ContentRegistry.RequireBlock("stone").Id;
        StalactiteBlock = HangingPart(Stone, FormationPart.Tip);
        StalagmiteBlock = StandingPart(Stone, FormationPart.Tip);
        LegacyRocks = [ContentRegistry.RequireBlock("sandstone").Id, ContentRegistry.RequireBlock("frost_stone").Id];
    }

    // The family's part key after "stalactite" or "stalagmite"
    private static string Suffix(FormationPart part) => part switch
    {
        FormationPart.Middle => "_middle",
        FormationPart.Base => "_base",
        _ => "",
    };

    private static ushort Require(ushort rock, string part) => Family.TryGetPart(rock, part, out var id)
        ? id
        : throw new InvalidOperationException($"Block family 'cave_formations' has no '{part}' for rock {rock}.");

    /// <summary>Whether <paramref name="rock"/> has formations of its own.</summary>
    public static bool HasFamily(ushort rock) => PartsByRock.ContainsKey(rock);

    /// <summary>The Legacy stalactite that hangs from <paramref name="host"/>: sandstone's or frost stone's over
    /// those, else stone's.</summary>
    public static ushort StalactiteFor(ushort host) => HangingPart(LegacyRocks.Contains(host) ? host : Stone, FormationPart.Tip);

    /// <summary>The Legacy stalagmite that stands on <paramref name="host"/>, by the same rule.</summary>
    public static ushort StalagmiteFor(ushort host) => StandingPart(LegacyRocks.Contains(host) ? host : Stone, FormationPart.Tip);

    /// <summary>The <paramref name="part"/> of a stalactite of <paramref name="rock"/>, which must have a family.</summary>
    public static ushort HangingPart(ushort rock, FormationPart part) => PartsByRock[rock][(int)part];

    /// <summary>The <paramref name="part"/> of a stalagmite of <paramref name="rock"/>, which must have a family.</summary>
    public static ushort StandingPart(ushort rock, FormationPart part) => PartsByRock[rock][3 + (int)part];

    /// <summary>Whether a ceiling cell (x, y, z) carries a stalactite, before the terrain checks.</summary>
    public static bool HasStalactite(int x, int y, int z)
    {
        var h = SplitMix64.Hash(x, y ^ z, WorldGenerationConfig.Seed ^ 0x5A1A);
        return (SplitMix64.Mix(h + StalactiteStream) >> 40) * (1f / (1 << 24))
               < WorldFeatureConfig.StalactiteChance;
    }

    /// <summary>Whether a floor cell (x, y, z) carries a stalagmite, before the terrain checks.</summary>
    public static bool HasStalagmite(int x, int y, int z)
    {
        var h = SplitMix64.Hash(x, y ^ z, WorldGenerationConfig.Seed ^ 0x5A1A);
        return (SplitMix64.Mix(h + StalagmiteStream) >> 40) * (1f / (1 << 24))
               < WorldFeatureConfig.StalagmiteChance;
    }

    /// <summary>The pass of the world's profile: tall formations in clusters (Dynamic, every part plain stone until
    /// <see cref="CaveFormationRocks"/> gives each chain its rock), else the Legacy one-cell points.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
            CaveFormationChains.Stamp(blocks, column, worldX0, worldY0, worldZ0);
        else
            StampCells(blocks, column, worldX0, worldY0, worldZ0);
    }

    /// <summary>
    /// The Legacy pass: stamps every formation this chunk holds: a stalactite on a hashed ceiling cell, a
    /// stalagmite on a hashed floor cell, and a stalagmite under a stalactite's own drip point
    /// (the first solid cell below it in its column, its own cell free). Runs on a generation
    /// worker thread after the carvers and the water, so a flooded cave stays bare.
    /// </summary>
    public static void StampCells(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var height = column.CarveTop((x << Chunk.SizeShift) | z);
            var top = Math.Min(height - WorldFeatureConfig.CaveFormationMinDepth,
                worldY0 + Chunk.Size - 2);
            for (var y = top; y >= worldY0; y--)
            {
                var ly = y - worldY0;
                if (ly <= 0) break;
                var i = Chunk.Idx(x, ly, z);
                if (blocks[i] != BlockType.Air) continue;

                var ceiling = BlockType.IsSolid(blocks[i + Chunk.Size]);
                var floor = BlockType.IsSolid(blocks[i - Chunk.Size]);
                if (ceiling && HasStalactite(worldX0 + x, y, worldZ0 + z))
                {
                    blocks[i] = StalactiteFor(blocks[i + Chunk.Size]);
                    StampDrip(blocks, x, y, z, worldY0);
                    continue;
                }
                if (floor && HasStalagmite(worldX0 + x, y, worldZ0 + z))
                    blocks[i] = StalagmiteFor(blocks[i - Chunk.Size]);
            }
        }
    }

    /// <summary>
    /// Every world y <see cref="Stamp"/> can write in a chunk over <paramref name="column"/>: a
    /// formation goes at a y at or below its column's <c>top</c>, at most
    /// <c>height - CaveFormationMinDepth &lt;= MaxHeight - CaveFormationMinDepth</c>, and a drip
    /// only below its stalactite. No lower bound: a cave may lie at any depth.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(int.MinValue, column.MaxHeight - WorldFeatureConfig.CaveFormationMinDepth);

    // Its drip point: the first free cell over the column's floor below it
    private static void StampDrip(ushort[] blocks, int x, int y, int z, int worldY0)
    {
        for (var drip = y - 1; drip > worldY0; drip--)
        {
            var dl = drip - worldY0;
            if (dl <= 0) break;
            var di = Chunk.Idx(x, dl, z);
            if (blocks[di] != BlockType.Air) break;
            if (blocks[di - Chunk.Size] == BlockType.Air) continue;
            if (BlockType.IsSolid(blocks[di - Chunk.Size])) blocks[di] = StalagmiteFor(blocks[di - Chunk.Size]);
            break;
        }
    }
}
