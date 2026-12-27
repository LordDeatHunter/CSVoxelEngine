using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// One solid box of the terrain a tumbling piece can hit: a whole solid cell, or a drawn box of a cell that collides by its
/// shape, the same cells and boxes as <see cref="BoxSweep"/>. <paramref name="Open"/> has the bit of every side
/// (<see cref="Chunk.CubeFaces"/> order) no whole solid cell covers, the only ones a body can be pushed out of, so a piece
/// sliding over a floor never catches on the seam between two of its blocks.
/// </summary>
internal readonly record struct SolidBox(Vector3 Min, Vector3 Max, int Open)
{
    private const int AllOpen = 0b111111;

    /// <summary>Replaces <paramref name="into"/> with the solid boxes of the cells min..max touches.</summary>
    internal static void Gather(ChunkManager chunks, Vector3 min, Vector3 max, List<SolidBox> into)
    {
        into.Clear();
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var id = chunks.GetBlockGlobal(x, y, z);
            if (!BlockType.IsSolid(id)) continue;
            var cell = new Vector3(x, y, z);
            if (FillsCell(id))
            {
                into.Add(new SolidBox(cell, cell + Vector3.One, OpenSides(chunks, x, y, z)));
                continue;
            }
            if (BlockType.OpenableById[id] && chunks.SwingingCells.Contains(x, y, z)) continue;
            foreach (var box in BlockShape.BoxesAt(id, chunks, x, y, z))
                into.Add(new SolidBox(cell + box.Min, cell + box.Max, AllOpen));
        }
    }

    private static bool FillsCell(ushort id) => BlockType.IsSolid(id) && !BlockType.OpenableById[id]
                                                && !BlockType.IsTreeWood(id) && !BlockType.CollidesByHitboxOf(id);

    /// <summary>The bits of the sides of a cell (<see cref="Chunk.CubeFaces"/> order) no whole solid cell covers.</summary>
    internal static int OpenSides(ChunkManager chunks, int x, int y, int z)
    {
        var open = 0;
        for (var side = 0; side < 6; side++)
        {
            var normal = Chunk.CubeFaces[side].normal;
            if (!FillsCell(chunks.GetBlockGlobal(x + (int)normal.X, y + (int)normal.Y, z + (int)normal.Z))) open |= 1 << side;
        }
        return open;
    }

    internal bool Contains(Vector3 p) =>
        p.X > Min.X && p.Y > Min.Y && p.Z > Min.Z && p.X < Max.X && p.Y < Max.Y && p.Z < Max.Z;

    /// <summary>How far outside <paramref name="side"/>'s plane <paramref name="p"/> is; negative inside.</summary>
    internal float Beyond(Vector3 p, int side)
    {
        var axis = PieceFace.AxisOf(side);
        return PieceFace.SignOf(side) > 0f ? p[axis] - Max[axis] : Min[axis] - p[axis];
    }
}
