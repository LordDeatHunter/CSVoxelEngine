using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>One end of a pipe network: the pipe cell, the side its arm leaves through, and the container's cell there.</summary>
public readonly record struct PipeEnd((int X, int Y, int Z) Pipe, int Face, (int X, int Y, int Z) Target);

/// <summary>
/// The pipe walk both pipe kinds share (plans/TODO.md P-20), GL-free: the pipes of a kind in the loaded chunks, and from
/// any one of them the ends of its network (each arm into something that is not a pipe of its kind,
/// <see cref="PipeShape.ConnectsTo"/>), up to <see cref="PipeConfig.MaxNetworkCells"/> pipes.
/// </summary>
public static class PipeNetworks
{
    private static readonly Dictionary<PipeKind, BlockIdMask> IdsByKind = new();

    /// <summary>Every loaded pipe cell of <paramref name="kind"/>.</summary>
    public static HashSet<(int X, int Y, int Z)> Pipes(ChunkManager chunks, PipeKind kind)
    {
        if (!IdsByKind.TryGetValue(kind, out var ids))
        {
            ids = new BlockIdMask(BlockType.Types.Values.Where(t => t.Pipe == kind).Select(t => t.Id));
            IdsByKind[kind] = ids;
        }
        return PaletteSweep.CellsHolding(chunks, ids).Select(c => c.Cell).ToHashSet();
    }

    /// <summary>The ends of the network holding the pipe at <paramref name="start"/>, marking its pipes in
    /// <paramref name="seen"/>.</summary>
    public static List<PipeEnd> EndsOf((int X, int Y, int Z) start, ChunkManager chunks, HashSet<(int X, int Y, int Z)> seen)
    {
        var kind = PipeShape.KindOf(chunks.GetBlockGlobal(start.X, start.Y, start.Z));
        var ends = new List<PipeEnd>();
        var queue = new Queue<(int X, int Y, int Z)>();
        seen.Add(start);
        queue.Enqueue(start);
        var visited = 0;
        while (queue.Count > 0 && visited++ < PipeConfig.MaxNetworkCells)
        {
            var at = queue.Dequeue();
            var mask = PipeShape.ConnectionMaskAt(chunks, at.X, at.Y, at.Z);
            for (var face = 0; face < SideRoles.Faces.Length; face++)
            {
                if ((mask & 1 << face) == 0) continue;
                var (dx, dy, dz) = SideRoles.Faces[face];
                var next = (at.X + dx, at.Y + dy, at.Z + dz);
                if (PipeShape.KindOf(chunks.GetBlockGlobal(next.Item1, next.Item2, next.Item3)) == kind)
                {
                    if (seen.Add(next)) queue.Enqueue(next);
                }
                else
                    ends.Add(new PipeEnd(at, face, next));
            }
        }
        return ends;
    }

    /// <summary>The side of <paramref name="pipe"/> whose neighbor is <paramref name="cell"/>, or -1 when it is not beside it.</summary>
    public static int FaceToward((int X, int Y, int Z) pipe, (int X, int Y, int Z) cell)
    {
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            var (dx, dy, dz) = SideRoles.Faces[face];
            if ((pipe.X + dx, pipe.Y + dy, pipe.Z + dz) == cell) return face;
        }
        return -1;
    }
}
