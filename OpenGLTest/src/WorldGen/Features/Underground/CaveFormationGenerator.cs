using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Cave formations: stone points hanging from cave ceilings and rising from cave floors, each taking the variant of
/// the rock it hangs from or stands on (sandstone, frost stone, else stone). A Legacy world decides them per cell from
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

    /// <summary>The plain stone formations, also the fallback over any rock without its own variant.</summary>
    public static readonly ushort StalactiteBlock;
    public static readonly ushort StalagmiteBlock;

    // Host rock id -> its own parts, indexed by FormationPart, hanging and standing
    private static readonly Dictionary<ushort, (ushort[] Hanging, ushort[] Standing)> Variants = new();
    private static readonly (ushort[] Hanging, ushort[] Standing) StoneParts;

    static CaveFormationGenerator()
    {
        StoneParts = PartsOf("");
        StalactiteBlock = StoneParts.Hanging[(int)FormationPart.Tip];
        StalagmiteBlock = StoneParts.Standing[(int)FormationPart.Tip];
        foreach (var rock in new[] { "sandstone", "frost_stone" })
            Variants[ContentRegistry.RequireBlock(rock).Id] = PartsOf(rock + "_");
    }

    // A rock's six parts: its tips keep the one-cell formations' names, so older worlds keep theirs
    private static (ushort[] Hanging, ushort[] Standing) PartsOf(string prefix)
    {
        ushort[] Of(string kind) =>
        [
            ContentRegistry.RequireBlock(prefix + kind).Id,
            ContentRegistry.RequireBlock(prefix + kind + "_middle").Id,
            ContentRegistry.RequireBlock(prefix + kind + "_base").Id,
        ];
        return (Of("stalactite"), Of("stalagmite"));
    }

    /// <summary>The stalactite that hangs from <paramref name="host"/>: its own variant, else stone's.</summary>
    public static ushort StalactiteFor(ushort host) => HangingPart(host, FormationPart.Tip);

    /// <summary>The stalagmite that stands on <paramref name="host"/>: its own variant, else stone's.</summary>
    public static ushort StalagmiteFor(ushort host) => StandingPart(host, FormationPart.Tip);

    /// <summary>The <paramref name="part"/> of a stalactite hanging from <paramref name="host"/>.</summary>
    public static ushort HangingPart(ushort host, FormationPart part) =>
        (Variants.TryGetValue(host, out var v) ? v : StoneParts).Hanging[(int)part];

    /// <summary>The <paramref name="part"/> of a stalagmite standing on <paramref name="host"/>.</summary>
    public static ushort StandingPart(ushort host, FormationPart part) =>
        (Variants.TryGetValue(host, out var v) ? v : StoneParts).Standing[(int)part];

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

    /// <summary>The self-contained pass: a Dynamic world classifies the chunk's cave biomes into a fresh map first.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic)
        {
            StampCells(blocks, column, worldX0, worldY0, worldZ0);
            return;
        }
        var map = new CaveBiomeMap();
        CaveFormationChains.Stamp(blocks, column, CaveBiomes.Fill(map, column, worldX0, worldY0, worldZ0) ? map : null,
            worldX0, worldY0, worldZ0);
    }

    /// <summary>The pass of the world's profile, reading the chunk's cave biomes from <paramref name="caves"/>
    /// (null: every cell plain).</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, CaveBiomeMap? caves, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
            CaveFormationChains.Stamp(blocks, column, caves, worldX0, worldY0, worldZ0);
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
