using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// The block pass of the earth pillars (<see cref="EarthPillars"/>, whose spires the heightmap already
/// raised as grass over dirt): it turns the pillar dirt of each band <see cref="PillarSite.IsStone"/> names
/// into stone, and digs the rare cobwebbed alcove at a pillar's foot, a one- or two-block hollow whose back
/// holds a loot chest (<c>pillar_chest</c>, sealed by the chunk fill like every generated loot chest) facing
/// out, with cobwebs draped over it. Runs after the strata (so its stone stays plain) and after the surface
/// scatter and the cliff vines, so it clears the plants from the alcove's mouth. Every write stays inside a pillar
/// column's dirt band (between its height less its soil depth and its height) or is one of the two cells over the
/// mouth's ground, which is what <see cref="WriteBand"/> bounds. A pure function of position and seed.
/// </summary>
internal static class EarthPillarStamp
{
    private static readonly ushort Chest;
    private static readonly ushort Cobweb;

    static EarthPillarStamp()
    {
        Chest = ContentRegistry.RequireBlock("pillar_chest").Id;
        Cobweb = ContentRegistry.RequireBlock("cobweb").Id;
    }

    /// <summary>The alcove a pillar digs: its back column (the chest), its mouth-side column (the same
    /// column when it is one block deep), the open ground column in front of it, the floor y the chest stands on
    /// (the mouth's ground height) and the chest's facing.</summary>
    internal readonly record struct Alcove(int InnerX, int InnerZ, int OuterX, int OuterZ, int MouthX, int MouthZ,
        int FloorY, byte Facing);

    /// <summary>
    /// The world-y band the stamp can write in a chunk column: from the lowest soil cell to two above the highest
    /// column top (every write is pillar dirt, an alcove cell inside it, or a plant cleared from the two cells over
    /// the mouth's ground). Off every pillar the stamp returns before writing.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column)
    {
        var min = int.MaxValue;
        for (var i = 0; i < column.Heights.Length; i++)
            min = Math.Min(min, column.Heights[i] - column.DirtDepth[i]);
        return new StampBand(min, column.MaxHeight + 2);
    }

    /// <summary>Lays the stone strata and digs the alcoves of every pillar reaching this chunk.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0,
        int worldZ0)
    {
        if (!EarthPillars.MayReachChunk(worldX0 >> Chunk.SizeShift, worldZ0 >> Chunk.SizeShift)) return;
        var yTop = worldY0 + Chunk.Size - 1;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var height = column.Heights[i];
            if (height - column.DirtDepth[i] > yTop || height < worldY0) continue;
            var top = EarthPillars.TopAt(worldX0 + x, worldZ0 + z, out var site);
            if (top != height) continue;
            StrataColumn(blocks, site, worldX0 + x, worldZ0 + z, x, z,
                Math.Max(worldY0, height - column.DirtDepth[i]), Math.Min(yTop, height), worldY0);
        }

        DigAlcoves(blocks, ref state, worldX0, worldY0, worldZ0);
    }

    // The stone bands of one pillar column, dirt cells only
    private static void StrataColumn(ushort[] blocks, PillarSite site, int worldX, int worldZ, int x, int z,
        int yMin, int yMax, int worldY0)
    {
        for (var y = yMin; y <= yMax; y++)
        {
            var index = Chunk.Idx(x, y - worldY0, z);
            if (blocks[index] != TerrainGenerator.SoilBlock || !site.IsStone(worldX, y, worldZ)) continue;
            blocks[index] = TerrainGenerator.RockBlock;
        }
    }

    // Every alcove whose cells fall in this chunk
    private static void DigAlcoves(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        const int cell = UplandsConfig.EarthPillarCellBlocks;
        var reach = EarthPillars.Reach + 1;
        var minX = (int)MathF.Floor((worldX0 - reach) / (float)cell);
        var maxX = (int)MathF.Floor((worldX0 + Chunk.Size + reach) / (float)cell);
        var minZ = (int)MathF.Floor((worldZ0 - reach) / (float)cell);
        var maxZ = (int)MathF.Floor((worldZ0 + Chunk.Size + reach) / (float)cell);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryPlanAlcove(EarthPillars.SiteAt(gx, gz), out var alcove)) continue;
            var y = alcove.FloorY + 1;
            var outerIsInner = alcove.OuterX == alcove.InnerX && alcove.OuterZ == alcove.InnerZ;
            ClearPlant(blocks, ref state, worldX0, worldY0, worldZ0, alcove.MouthX, y, alcove.MouthZ);
            ClearPlant(blocks, ref state, worldX0, worldY0, worldZ0, alcove.MouthX, y + 1, alcove.MouthZ);
            Write(blocks, ref state, worldX0, worldY0, worldZ0, alcove.InnerX, y, alcove.InnerZ, Chest, alcove.Facing);
            Write(blocks, ref state, worldX0, worldY0, worldZ0, alcove.InnerX, y + 1, alcove.InnerZ, Cobweb, 0);
            if (outerIsInner) continue;
            // Webs drape the top of the mouth; its lower cell stays open, so the chest shows from outside
            Write(blocks, ref state, worldX0, worldY0, worldZ0, alcove.OuterX, y + 1, alcove.OuterZ, Cobweb, 0);
            Write(blocks, ref state, worldX0, worldY0, worldZ0, alcove.OuterX, y, alcove.OuterZ, BlockType.Air, 0);
        }
    }

    // A plant (any replaceable cell but air) over the mouth's ground, cleared so it never hides the chest
    private static void ClearPlant(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, int x,
        int y, int z)
    {
        var lx = x - worldX0;
        var ly = y - worldY0;
        var lz = z - worldZ0;
        if ((uint)lx >= Chunk.Size || (uint)ly >= Chunk.Size || (uint)lz >= Chunk.Size) return;
        var id = blocks[Chunk.Idx(lx, ly, lz)];
        if (id == BlockType.Air || !BlockType.IsReplaceable(id)) return;
        StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(lx, ly, lz), BlockType.Air, 0);
    }

    // One alcove cell, when it lies in this chunk
    private static void Write(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, int x, int y,
        int z, ushort id, byte cellState)
    {
        var lx = x - worldX0;
        var ly = y - worldY0;
        var lz = z - worldZ0;
        if ((uint)lx >= Chunk.Size || (uint)ly >= Chunk.Size || (uint)lz >= Chunk.Size) return;
        StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(lx, ly, lz), id, cellState);
    }

    /// <summary>
    /// The alcove <paramref name="site"/> digs, if it rolls one and it fits: walking out from the center along
    /// its direction, the last pillar column is the alcove's mouth side and the one before it (when there is
    /// one) its back; the first column past the pillar is the ground the alcove opens onto, which must stand
    /// within a block of the pillar's own ground. Both alcove columns must keep at least a block of roof over
    /// the two-block hollow and hold it inside their dirt band. Reads only finished column data, so it is a
    /// pure function of the site.
    /// </summary>
    internal static bool TryPlanAlcove(PillarSite site, out Alcove alcove)
    {
        alcove = default;
        if (!site.RollsAlcove) return false;
        var (dx, dz) = site.AlcoveDirection;
        var edge = -1;
        for (var k = 0; k <= EarthPillars.Reach; k++)
        {
            if (site.TopAt(site.CenterX + k * dx, site.CenterZ + k * dz) == int.MinValue) break;
            edge = k;
        }
        if (edge < 0 || edge == EarthPillars.Reach) return false;

        var mouthX = site.CenterX + (edge + 1) * dx;
        var mouthZ = site.CenterZ + (edge + 1) * dz;
        var floor = HeightAt(mouthX, mouthZ, out _);
        if (Math.Abs(floor - site.BaseY) > 1) return false;

        var outerX = site.CenterX + edge * dx;
        var outerZ = site.CenterZ + edge * dz;
        var innerX = edge >= 1 ? outerX - dx : outerX;
        var innerZ = edge >= 1 ? outerZ - dz : outerZ;
        if (!Holds(outerX, outerZ, floor) || !Holds(innerX, innerZ, floor)) return false;

        alcove = new Alcove(innerX, innerZ, outerX, outerZ, mouthX, mouthZ, floor, FacingOf(dx, dz));
        return true;
    }

    // Whether a pillar column can hold the two-block hollow over floor with a roof above, inside its dirt band
    private static bool Holds(int x, int z, int floor)
    {
        var height = HeightAt(x, z, out var soil);
        return height >= floor + 4 && height - soil <= floor + 1;
    }

    private static int HeightAt(int x, int z, out int soil)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        soil = column.DirtDepth[i];
        return column.Heights[i];
    }

    // The horizontal facing whose front looks along (dx, dz): north -Z 0, south +Z 1, west -X 2, east +X 3
    private static byte FacingOf(int dx, int dz) => dz < 0 ? (byte)0 : dz > 0 ? (byte)1 : dx < 0 ? (byte)2 : (byte)3;
}
