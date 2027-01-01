using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Ents;
using VoxelEngine.WorldGen.Mires;
using VoxelEngine.WorldGen.Uplands;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Lays a bamboo grove (<see cref="BambooGroves"/>) into a chunk: leaf litter over its soil, and the culms. A culm is one
/// column of <c>bamboo</c> cells, each cell's state its form (bare, with side leaves, in the crown) times the place of
/// the stalk in the cell, which the whole culm shares. Whether a culm stands, and how tall, is judged from its column
/// alone and never from the chunk's blocks, so the chunks one spans agree. Stamped before the trees, whose crowns keep
/// out of its cells. The far terrain runs the same stamp, so a grove looks the same from kilometers away.
/// </summary>
internal static class BambooStamp
{
    private const int CulmSalt = 0x0BA4B2;

    /// <summary>How many places in its cell a culm can stand (the block's stages come in runs of this many).</summary>
    internal const int Places = 5;

    // The forms, in the order of the block's stages
    private const int Bare = 0;
    private const int Leafy = 1;
    private const int Crown = 2;

    // The cells under a culm's tip that are its crown, and the ones under those that may carry side leaves
    private const int CrownCells = 3;
    private const int LeafyCells = 4;

    private static readonly ushort Bamboo = ContentRegistry.RequireBlock("bamboo").Id;
    private static readonly ushort Litter = ContentRegistry.RequireBlock("bamboo_litter").Id;
    private static readonly ushort JungleMudBlock = ContentRegistry.RequireBlock("jungle_mud").Id;

    /// <summary>The world y range a grove writes: the ground cell up to the tallest culm's tip.</summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight, column.MaxHeight + BambooConfig.MaxHeight);

    /// <summary>Stamps the part of a grove that lies in the chunk.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (BambooGroves.Meeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1) is not { } site) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var (wx, wz) = (worldX0 + x, worldZ0 + z);
            var inside = site.Inside(wx, wz);
            if (inside < -BambooConfig.LitterFray) continue;
            var i = (x << Chunk.SizeShift) | z;
            if (!IsPlainGround(column, i)) continue;

            var ground = column.Heights[i] - worldY0;
            if (ground is >= 0 and < Chunk.Size && BambooGroves.HasLitter(site, wx, wz))
            {
                ref var top = ref blocks[Chunk.Idx(x, ground, z)];
                if (top == TerrainGenerator.SurfaceBlock || top == TerrainGenerator.SoilBlock || top == JungleMudBlock) top = Litter;
            }

            // A chunk the culm cannot reach asks nothing about it
            if (ground + 1 >= Chunk.Size || ground + BambooConfig.MaxHeight < 0) continue;
            var height = CulmHeight(site, inside, wx, wz, out var hash);
            if (height == 0 || !Holds(column, i, wx, wz)) continue;
            var place = (int)(SplitMix64.Unit(hash, 3) * Places);
            for (var n = Math.Max(0, -ground - 1); n < height && ground + 1 + n < Chunk.Size; n++)
            {
                var cell = Chunk.Idx(x, ground + 1 + n, z);
                if (blocks[cell] != BlockType.Air) continue;
                blocks[cell] = Bamboo;
                (state ??= new byte[Chunk.BlockCount])[cell] = (byte)(FormOf(hash, height - 1 - n) * Places + place);
            }
        }
    }

    // The culm's height, or 0 where none stands: thicker in some patches, thinner and lower toward the edge, none on a path
    private static int CulmHeight(BambooGroves.Site site, float inside, int x, int z, out ulong hash)
    {
        hash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ CulmSalt);
        var full = MathUtils.SmoothStep(0f, BambooConfig.EdgeFade, inside);
        var roll = SplitMix64.Unit(hash, 0);
        if (roll >= full * BambooConfig.DenseShare) return 0;
        if (roll >= full * MathUtils.Lerp(BambooConfig.SparseShare, BambooConfig.DenseShare, site.Patch(x, z))) return 0;
        if (site.IsOpen(x, z)) return 0;
        var low = MathUtils.Lerp(BambooConfig.EdgeHeight, BambooConfig.MinHeight, full);
        var high = MathUtils.Lerp(BambooConfig.MinHeight, BambooConfig.MaxHeight, full);
        return (int)MathF.Round(MathUtils.Lerp(low, high, SplitMix64.Unit(hash, 1)));
    }

    // The form of the cell so many under the culm's tip
    private static int FormOf(ulong hash, int underTip)
    {
        if (underTip < CrownCells) return Crown;
        if (underTip >= CrownCells + LeafyCells) return Bare;
        return SplitMix64.Unit(hash, 4 + underTip) < 0.5f ? Leafy : Bare;
    }

    // Dry soil of the host's own: no shore, no rock face, no overhang or arch over it
    private static bool IsPlainGround(ColumnData column, int i) =>
        column.Biomes[i] is Biome.Jungle or Biome.Forest && column.DirtDepth[i] != 0
        && column.Heights[i] >= column.WaterLevel[i] && !TerrainGenerator.IsBeachHeight(column.Heights[i])
        && (column.Funky is not { } funky || funky.Solid[i] == UInt128.Zero);

    // Whether the ground stays whole under the culm and nothing stamped later takes its column
    private static bool Holds(ColumnData column, int i, int x, int z)
    {
        var ground = column.Heights[i];
        return !MirePits.Meets(x, z, x, z) && !CenoteGenerator.IsNear(x, z) && !JungleShafts.IntersectsDisc(x, z, 1)
               && !HillOutcrops.IsNear(x, z) && !BigBoulders.IsNear(x, z) && !EntSites.IsNear(x, z)
               && !(WorldGenerationConfig.NoiseCavesEnabled && NoiseCaves.CarvesAt(x, ground, z, column, i))
               && !(WorldGenerationConfig.WormCavesEnabled && WormCarver.CarvesAt(x, ground, z, column, i))
               && !SeaCliffCarver.CarvesAt(x, ground, z, column, i);
    }
}
