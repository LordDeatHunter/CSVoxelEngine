using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// The six sides of a machine of any size: a side of a machine structure is its whole face, so a chest or a pipe against any
/// cell of it counts, never one of the structure's own cells. GL-free.
/// </summary>
public static class MachineSides
{
    /// <summary>Every cell of the block or multiblock <paramref name="cell"/> belongs to.</summary>
    public static HashSet<(int X, int Y, int Z)> CellsOf(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        if (!Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out var anchor, out var facing, out var type)
            || type?.Multiblock is not { } pattern)
            return [cell];
        var cells = new HashSet<(int X, int Y, int Z)>();
        foreach (var part in pattern.CellsAt(facing))
            cells.Add(((int)anchor.X + part.X, (int)anchor.Y + part.Y, (int)anchor.Z + part.Z));
        return cells;
    }

    /// <summary>Each cell against side <paramref name="face"/> of the machine at <paramref name="cell"/>, with the machine's
    /// own cell it lies against.</summary>
    public static List<((int X, int Y, int Z) Own, (int X, int Y, int Z) Against)> Against(ChunkManager chunks,
        (int X, int Y, int Z) cell, int face)
    {
        var own = CellsOf(chunks, cell);
        var (dx, dy, dz) = SideRoles.Faces[face];
        var against = new List<((int X, int Y, int Z) Own, (int X, int Y, int Z) Against)>();
        foreach (var at in own)
        {
            var next = (at.X + dx, at.Y + dy, at.Z + dz);
            if (!own.Contains(next)) against.Add((at, next));
        }
        return against;
    }

    /// <summary>What the cell <paramref name="against"/> side <paramref name="face"/> of a machine is to it.</summary>
    public static SideLink LinkAt(ChunkManager chunks, (int X, int Y, int Z) against, int face)
    {
        var (x, y, z) = against;
        if (ChestManager.TryProfileAt(chunks, x, y, z, out _)) return chunks.IsChestBarred(x, y, z) ? SideLink.None : SideLink.Chest;
        return PipeShape.KindOf(chunks.GetBlockGlobal(x, y, z)) == PipeKind.Item
               && (PipeShape.ConnectionMaskAt(chunks, x, y, z) & 1 << SideRoles.Opposite(face)) != 0
            ? SideLink.Pipe
            : SideLink.None;
    }

    /// <summary>What stands against side <paramref name="face"/> of the machine at <paramref name="cell"/>: the first thing it
    /// trades with there, else the first block (a shaft, water, stone; 0 for air).</summary>
    public static (SideLink Link, ushort BlockId) Look(ChunkManager chunks, (int X, int Y, int Z) cell, int face)
    {
        ushort block = 0;
        foreach (var (_, at) in Against(chunks, cell, face))
        {
            var id = chunks.GetBlockGlobal(at.X, at.Y, at.Z);
            if (LinkAt(chunks, at, face) is var link and not SideLink.None) return (link, id);
            if (block == 0) block = id;
        }
        return (SideLink.None, block);
    }
}
