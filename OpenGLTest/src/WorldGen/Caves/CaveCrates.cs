using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// The crates left on cave floors (tuning <see cref="CrateConfig"/>): a pass over a chunk right after
/// <see cref="CaveDressing"/>, every decision a hash of the cell and the seed read against the chunk's own cells. A
/// crate stands on rock or soil against a wall, with air over it, never in the magma deep, a sea hollow or a
/// volcano's dungeon, and only where it leaves the way round it open (<see cref="LeavesTheWayOpen"/>). They are lone
/// finds, far rarer than the pots, and likelier in the caves round an abandoned outpost; which crate it is follows
/// the depth and the cave biome (<see cref="KindAt"/>). One in a few carries a second crate, some stand with the lid
/// askew, and each is turned by its hash. A crate never stands on a chunk's border cells, whose neighbors the chunk
/// cannot read. Dynamic worlds only; the far LOD draws none.
/// </summary>
public static class CaveCrates
{
    private const ulong Salt = 0xC4A7E5UL;

    // The weight table's columns
    private const int Wooden = 0, Barrel = 1, Tool = 2, Reinforced = 3;

    // Weights per depth tier (shallow, middle, deep) in the columns' order: supplies near the surface, tools and
    // banded crates deeper down
    private static readonly int[][] DepthWeights = [[6, 3, 1, 0], [4, 2, 3, 1], [3, 1, 3, 2]];

    // The eight cells round a cell, clockwise from north: the even ones share a face with it
    private static readonly (int X, int Z)[] Ring = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    /// <summary>The crates the pass stands, in the weight table's order: the wooden crate, the provision barrel, the
    /// tool crate and the reinforced crate. Resolved once in the static constructor.</summary>
    public static readonly ushort[] Kinds;

    static CaveCrates()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        Kinds = [Block("wooden_crate"), Block("provision_barrel"), Block("tool_crate"), Block("reinforced_crate")];
    }

    /// <summary>Stands the crates of the chunk at world origin (worldX0, worldY0, worldZ0). <paramref name="caves"/>
    /// is its cave biome map, null when every cell is plain.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, CaveBiomeMap? caves, int worldX0,
        int worldY0, int worldZ0)
    {
        var cells = caves?.Cells;
        var chance = CrateConfig.CaveChance * (NearOutpost(worldX0, worldY0, worldZ0) ? CrateConfig.OutpostNearBoost : 1f);
        var bottom = Math.Max(1, WorldGenerationConfig.BarrierTopY + 1 - worldY0);
        var volcano = VolcanoStamp.DungeonOver(worldX0, worldY0, worldZ0);

        for (var x = 1; x < Chunk.SizeMask; x++)
        for (var z = 1; z < Chunk.SizeMask; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            // The cell over a crate is read too, so the top row holds none
            var top = Math.Min(Chunk.SizeMask - 1, column.UndergroundTop(ci) - 1 - worldY0);
            int wx = worldX0 + x, wz = worldZ0 + z;
            for (var y = top; y >= bottom; y--)
            {
                var idx = Chunk.Idx(x, y, z);
                if (blocks[idx] != BlockType.Air) continue;
                var wy = worldY0 + y;
                var hash = HellBiomes.Hash(wx, wy, wz, Salt);
                if (SplitMix64.Unit(hash, 0) >= chance) continue;

                var depth = column.Heights[ci] - wy;
                var cave = cells is null ? CaveBiome.Plain : (CaveBiome)cells[idx];
                if (depth < CrateConfig.CaveMinDepth || cave == CaveBiome.MagmaDeep || !Stands(blocks, x, y, z)) continue;
                if (volcano.Exists && VolcanoShape.InDeepBox(volcano, wx, wy, wz, wx, wy, wz)) continue;
                if (CaveDressing.InSeaHollow(column, ci, wx, wy, wz)) continue;

                var kind = KindAt(depth, cave, SplitMix64.Unit(hash, 1));
                var stacked = y + 2 <= Chunk.SizeMask && blocks[idx + 2 * Chunk.Size] == BlockType.Air
                                                      && SplitMix64.Unit(hash, 2) < CrateConfig.StackChance;
                // Only the top crate of a stack can stand open: a lid askew would cut into the crate on it
                StructureStamper.WriteCell(blocks, ref state, idx, kind, StateFor(kind, hash, !stacked));
                if (!stacked) continue;
                var upper = (hash & 1) == 0 ? kind : Kinds[Wooden];
                StructureStamper.WriteCell(blocks, ref state, idx + Chunk.Size, upper, StateFor(upper, hash >> 7, true));
            }
        }
    }

    /// <summary>
    /// Which crate stands <paramref name="depth"/> blocks under its column's top in a <paramref name="cave"/> cell,
    /// for a 0..1 <paramref name="roll"/>: supplies and barrels near the surface, tool and reinforced crates a
    /// growing share from <see cref="CrateConfig.MidDepth"/> and <see cref="CrateConfig.DeepDepth"/> down. The damp
    /// and the cold caves (fungal, jungle, frozen) keep more provisions, the desert's more plain crates, and a crystal
    /// cave more of the banded ones.
    /// </summary>
    public static ushort KindAt(int depth, CaveBiome cave, float roll)
    {
        Span<int> weights = stackalloc int[4];
        DepthWeights[depth >= CrateConfig.DeepDepth ? 2 : depth >= CrateConfig.MidDepth ? 1 : 0].CopyTo(weights);
        switch (cave)
        {
            case CaveBiome.Fungal or CaveBiome.JungleEcho or CaveBiome.UnderJungle or CaveBiome.FrozenEcho: weights[Barrel] *= 2; break;
            case CaveBiome.DesertEcho: weights[Wooden] *= 2; break;
            case CaveBiome.Crystal: weights[Reinforced] *= 2; break;
        }

        var total = 0;
        foreach (var weight in weights) total += weight;
        var pick = (int)(MathUtils.Clamp01(roll) * total);
        for (var kind = 0; kind < weights.Length; kind++)
        {
            pick -= weights[kind];
            if (pick < 0) return Kinds[kind];
        }
        return Kinds[Wooden];
    }

    /// <summary>
    /// Whether a crate in the air cell (x, y, z) leaves the way round it open: of the eight cells round it, the ones a
    /// body can stand in (open at the crate's row and the one over it) that share a face with it form one unbroken
    /// run. A corridor one cell wide, or a corner a body would have to cut through the crate, has two runs and is
    /// refused. Reads only the chunk's own cells, so the caller keeps off its border.
    /// </summary>
    internal static bool LeavesTheWayOpen(ushort[] blocks, int x, int y, int z)
    {
        Span<bool> open = stackalloc bool[Ring.Length];
        for (var i = 0; i < Ring.Length; i++)
        {
            var idx = Chunk.Idx(x + Ring[i].X, y, z + Ring[i].Z);
            open[i] = !BlockType.IsSolid(blocks[idx]) && !BlockType.IsSolid(blocks[idx + Chunk.Size]);
        }

        var runs = 0;
        for (var i = 0; i < Ring.Length; i++)
        {
            if (!open[i] || open[(i + Ring.Length - 1) % Ring.Length]) continue;
            // A run starts here: it counts when it holds a cell sharing a face with the crate's
            for (var j = i; open[j % Ring.Length] && j < i + Ring.Length; j++)
            {
                if (j % 2 != 0) continue;
                runs++;
                break;
            }
        }
        return runs <= 1;
    }

    // An air cell a crate can stand in: on a rock or soil floor, air over it, against a wall, the way round it open
    private static bool Stands(ushort[] blocks, int x, int y, int z)
    {
        var below = blocks[Chunk.Idx(x, y - 1, z)];
        if (!BlockType.IsSolid(below) || !BlockType.Occludes(below) || BlockType.IsTreeWood(below)) return false;
        if (blocks[Chunk.Idx(x, y + 1, z)] != BlockType.Air) return false;
        var walled = false;
        for (var i = 0; i < Ring.Length && !walled; i += 2)
            walled = BlockType.Occludes(blocks[Chunk.Idx(x + Ring[i].X, y, z + Ring[i].Z)]);
        return walled && LeavesTheWayOpen(blocks, x, y, z);
    }

    // The state byte of a crate: a hashed facing for the ones that turn (a barrel is round and keeps 0), and the
    // open bit for some of those whose lid can lie askew
    private static byte StateFor(ushort kind, ulong hash, bool mayStandOpen)
    {
        if (kind == Kinds[Barrel]) return 0;
        var cellState = (byte)((hash >> 20) & 3);
        if (mayStandOpen && BlockType.OpenableById[kind] && SplitMix64.Unit(hash, 3) < CrateConfig.AjarChance)
            cellState |= DoorState.OpenBit;
        return cellState;
    }

    // Whether the chunk lies in the caves round an abandoned outpost
    private static bool NearOutpost(int worldX0, int worldY0, int worldZ0)
    {
        if (!OutpostConfig.Enabled) return false;
        const int half = Chunk.Size / 2;
        const int reach = CrateConfig.OutpostNearRadius + half;
        foreach (var (cellX, cellZ) in OutpostSites.CellsReaching(worldX0, worldZ0))
        {
            if (!OutpostSites.TryGetSite(cellX, cellZ, out var site)) continue;
            if (Math.Abs(site.CenterX - worldX0 - half) <= reach && Math.Abs(site.CenterZ - worldZ0 - half) <= reach
                                                                 && Math.Abs(site.FloorY - worldY0 - half) <= reach)
                return true;
        }
        return false;
    }
}
