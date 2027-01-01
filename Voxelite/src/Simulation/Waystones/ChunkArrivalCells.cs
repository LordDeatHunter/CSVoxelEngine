using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Simulation.Waystones;

/// <summary>The live chunks as the waystone arrival search reads them: an unloaded cell is
/// <see cref="ArrivalCell.Unloaded"/>, a fluid <see cref="ArrivalCell.Blocked"/>, a solid block
/// <see cref="ArrivalCell.Solid"/>, anything else <see cref="ArrivalCell.Open"/>. A waystone block with a horizontal
/// facing (the pyramid's) sends its travelers looking along its front.</summary>
public sealed class ChunkArrivalCells(ChunkManager chunks) : IArrivalCells
{
    public ArrivalCell At(int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out _)) return ArrivalCell.Unloaded;
        if (BlockType.IsFluid(id)) return ArrivalCell.Blocked;
        return BlockType.IsSolid(id) ? ArrivalCell.Solid : ArrivalCell.Open;
    }

    public (int X, int Z)? LookOf(int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out var state)) return null;
        if (BlockType.ById[id] is not { Waystone: true, HasHorizontalFacing: true }) return null;
        var front = HorizontalFacing.FrontOf(state & 3);
        return ((int)MathF.Round(front.X), (int)MathF.Round(front.Z));
    }
}
