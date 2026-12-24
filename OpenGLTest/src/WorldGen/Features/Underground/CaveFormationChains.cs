using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// A Dynamic world's cave formations: stalactites and stalagmites one to <see cref="CaveLifeConfig.FormationMaxLength"/>
/// cells long (base, middles, tip; <see cref="FormationPart"/>), standing in clusters with bare caves between and
/// sized to the room they grow in. The pass walks each column of the chunk down through its rooms (a run of air with
/// rock over or under it, at least <see cref="WorldFeatureConfig.CaveFormationMinDepth"/> under the column's top):
/// <list type="bullet">
/// <item>a ceiling cell roots a stalactite when its hash falls under <see cref="RootChance"/>, a coarse
/// <see cref="ValueLattice"/> that is high in the clusters and near zero between them;</item>
/// <item>in a room <see cref="CaveLifeConfig.FormationColumnMinHeight"/> to
/// <see cref="CaveLifeConfig.FormationColumnMaxHeight"/> high, some stalactites meet the floor as a thin column, the
/// two halves joining at their middles;</item>
/// <item>otherwise its length is a skewed roll times the room's free height, so a low passage grows short points and a
/// high hall long ones, and it may drip a stalagmite under it; a floor cell may root a stalagmite of its own;</item>
/// <item>every formation but a column leaves <see cref="CaveLifeConfig.FormationHeadroom"/> air cells between ceiling
/// and floor, so no passage a player walks through is closed, and a room that low grows none.</item>
/// </list>
/// A room is read only inside the chunk: a neighbor outside counts as closed, so a room cut by the chunk's floor is no
/// taller than its part inside, and a formation never crosses into another chunk. A point that a lava lake will fill
/// shortens a stalactite above it and keeps any stalagmite or column off it, so nothing is left floating over the
/// lava. Each part takes the variant of its rock; plain stone in an echo cave takes the echo's rock, which the cave
/// palette lays after this pass.
/// </summary>
public static class CaveFormationChains
{
    private const int ClusterSalt = 0x5A1B;
    private const int HangSalt = 0x5A1C;
    private const int StandSalt = 0x5A1D;
    private const int LengthSalt = 0x5A1E;

    // Lava lake plans live in cells of this size from LavaMaxY down, so no point lies higher than this
    private const int LavaLakeTop = WorldGenerationConfig.LavaMaxY + (1 << WorldGenerationConfig.CaveLavaLakeCellShift);

    private static readonly ushort Rock = ContentRegistry.RequireBlock("stone").Id;

    /// <summary>The share of ceiling or floor cells at (x, y, z) that root a formation: high in a cluster, almost none
    /// between.</summary>
    public static float RootChance(int x, int y, int z)
    {
        var cluster = ValueLattice.Sample(x, y, z, CaveLifeConfig.FormationClusterSpacing, ClusterSalt);
        var weight = MathUtils.SmoothStep(CaveLifeConfig.FormationClusterFrom, CaveLifeConfig.FormationClusterFull, cluster);
        return MathUtils.Lerp(CaveLifeConfig.FormationLoneChance, CaveLifeConfig.FormationClusterChance, weight);
    }

    /// <summary>Whether the ceiling cell (x, y, z) roots a stalactite, before the terrain checks.</summary>
    public static bool HasHangingRoot(int x, int y, int z) => Roll(x, y, z, HangSalt, 0) < RootChance(x, y, z);

    /// <summary>Whether the floor cell (x, y, z) roots a stalagmite of its own, before the terrain checks.</summary>
    public static bool HasStandingRoot(int x, int y, int z) => Roll(x, y, z, StandSalt, 0) < RootChance(x, y, z);

    /// <summary>The part at <paramref name="k"/> cells from the rock of a formation <paramref name="length"/> long.</summary>
    public static FormationPart ChainPart(int k, int length) =>
        k == length - 1 ? FormationPart.Tip : k == 0 && length >= 3 ? FormationPart.Base : FormationPart.Middle;

    /// <summary>The part at <paramref name="k"/> cells from the rock of one half, <paramref name="length"/> long, of a
    /// column: no tip, the halves meet at their middles.</summary>
    public static FormationPart ColumnPart(int k, int length) =>
        k == 0 && length >= 2 ? FormationPart.Base : FormationPart.Middle;

    /// <summary>Stamps every formation this chunk holds. Runs on a generation worker thread after the carvers and the
    /// sea, before the pools, so a flooded cave stays bare.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, CaveBiomeMap? caves, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var height = column.CarveTop((x << Chunk.SizeShift) | z);
            var ly = Math.Min(height - WorldFeatureConfig.CaveFormationMinDepth, worldY0 + Chunk.Size - 2) - worldY0;
            while (ly >= 1)
            {
                if (blocks[Chunk.Idx(x, ly, z)] != BlockType.Air)
                {
                    ly--;
                    continue;
                }
                var hi = ly;
                while (ly > 0 && blocks[Chunk.Idx(x, ly - 1, z)] == BlockType.Air) ly--;
                var lo = ly;
                var room = new Room(x, z, lo, hi, worldX0, worldY0, worldZ0);
                StampRoom(blocks, caves, room);
                ly = lo - 1;
            }
        }
    }

    // One run of air in a column, local y lo..hi, and the chunk's world origin
    private readonly record struct Room(int X, int Z, int Lo, int Hi, int WorldX0, int WorldY0, int WorldZ0)
    {
        public int Height => Hi - Lo + 1;
        public int Wx => WorldX0 + X;
        public int Wz => WorldZ0 + Z;
    }

    private static void StampRoom(ushort[] blocks, CaveBiomeMap? caves, in Room room)
    {
        // Rock over the top cell (the run starts at the depth line, whose cell over it is always inside the chunk),
        // rock under the bottom one only when that lies inside the chunk
        var ceilingId = blocks[Chunk.Idx(room.X, room.Hi + 1, room.Z)];
        var ceiling = BlockType.IsSolid(ceilingId);
        var floorId = room.Lo >= 1 ? blocks[Chunk.Idx(room.X, room.Lo - 1, room.Z)] : BlockType.Air;
        var floor = BlockType.IsSolid(floorId);
        if (!ceiling && !floor) return;

        var budget = room.Height - CaveLifeConfig.FormationHeadroom;
        var used = 0;
        var stood = false;
        var hiY = room.WorldY0 + room.Hi;
        var loY = room.WorldY0 + room.Lo;

        if (ceiling && HasHangingRoot(room.Wx, hiY, room.Wz))
        {
            var hangHost = HostOf(ceilingId, caves, Chunk.Idx(room.X, room.Hi, room.Z));
            if (floor && TryColumn(blocks, caves, room, hangHost, floorId)) return;
            if (budget < 1) return;

            var length = Length(room.Wx, hiY, room.Wz, 1, budget);
            for (var k = 0; k < length; k++)
            {
                if (!InLavaLake(room.Wx, hiY - k, room.Wz)) continue;
                length = k;
                break;
            }
            for (var k = 0; k < length; k++)
                blocks[Chunk.Idx(room.X, room.Hi - k, room.Z)] =
                    CaveFormationGenerator.HangingPart(hangHost, ChainPart(k, length));
            used = length;

            if (floor && Roll(room.Wx, hiY, room.Wz, LengthSalt, 2) < CaveLifeConfig.FormationDripShare)
                stood = TryStand(blocks, caves, room, floorId, Length(room.Wx, hiY, room.Wz, 3, budget - used), ref used);
        }

        if (stood || !floor || !HasStandingRoot(room.Wx, loY, room.Wz)) return;
        TryStand(blocks, caves, room, floorId, Length(room.Wx, loY, room.Wz, 4, budget - used), ref used);
    }

    // A stalagmite of `length` cells on the room's floor, unless no room is left or a lava lake will fill its root
    private static bool TryStand(ushort[] blocks, CaveBiomeMap? caves, in Room room, ushort floorId, int length,
        ref int used)
    {
        if (length < 1 || InLavaLake(room.Wx, room.WorldY0 + room.Lo, room.Wz)) return false;
        var host = HostOf(floorId, caves, Chunk.Idx(room.X, room.Lo, room.Z));
        for (var k = 0; k < length; k++)
            blocks[Chunk.Idx(room.X, room.Lo + k, room.Z)] = CaveFormationGenerator.StandingPart(host, ChainPart(k, length));
        used += length;
        return true;
    }

    // A column filling the whole room, its halves meeting at their middles, when the room's height suits one
    private static bool TryColumn(ushort[] blocks, CaveBiomeMap? caves, in Room room, ushort hangHost, ushort floorId)
    {
        var height = room.Height;
        if (height < CaveLifeConfig.FormationColumnMinHeight || height > CaveLifeConfig.FormationColumnMaxHeight) return false;
        if (Roll(room.Wx, room.WorldY0 + room.Hi, room.Wz, LengthSalt, 0) >= CaveLifeConfig.FormationColumnShare) return false;
        for (var y = room.Lo; y <= room.Hi; y++)
            if (InLavaLake(room.Wx, room.WorldY0 + y, room.Wz)) return false;

        var standHost = HostOf(floorId, caves, Chunk.Idx(room.X, room.Lo, room.Z));
        var hanging = height / 2;
        var standing = height - hanging;
        for (var k = 0; k < hanging; k++)
            blocks[Chunk.Idx(room.X, room.Hi - k, room.Z)] =
                CaveFormationGenerator.HangingPart(hangHost, ColumnPart(k, hanging));
        for (var k = 0; k < standing; k++)
            blocks[Chunk.Idx(room.X, room.Lo + k, room.Z)] =
                CaveFormationGenerator.StandingPart(standHost, ColumnPart(k, standing));
        return true;
    }

    // A formation's length: a skewed roll times the free cells it may take, at most FormationMaxLength; 0 when none
    private static int Length(int x, int y, int z, int index, int free)
    {
        var max = Math.Min(CaveLifeConfig.FormationMaxLength, free);
        if (max < 1) return 0;
        var roll = MathF.Pow(Roll(x, y, z, LengthSalt, index), CaveLifeConfig.FormationLengthPower);
        return Math.Min(max, 1 + (int)(roll * max));
    }

    // The rock a formation copies: plain stone in an echo cave is that echo's rock, which the palette lays later
    private static ushort HostOf(ushort rock, CaveBiomeMap? caves, int cell) =>
        rock == Rock && caves is not null ? CaveBiomes.Palette((CaveBiome)caves.Cells[cell]).Stone : rock;

    private static bool InLavaLake(int x, int y, int z) => y < LavaLakeTop && CaveLavaLakes.Contains(x, y, z);

    private static float Roll(int x, int y, int z, int salt, int index) =>
        SplitMix64.Unit(SplitMix64.Hash(x ^ (y * 0x1F1F1), z, WorldGenerationConfig.Seed ^ salt), index);
}
