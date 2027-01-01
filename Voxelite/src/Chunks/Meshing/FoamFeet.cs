using VoxelEngine.Simulation.Fluids;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Where moving water comes down onto flat water: the foot of a fall, or the last cell of a stream lying on a pool. The
/// mesher records them (<see cref="ChunkMeshData.FoamFeet"/>) and marks the pool's surface round them, and
/// <see cref="Particles.Foam.WaterFoam"/> churns foam there. A foot is the moving cell's local index with a bit for each
/// side that has the pool's open surface before it.
/// </summary>
internal static class FoamFeet
{
    private const int SideShift = 3 * SizeShift;

    /// <summary>The sides a foot can have open water at, in the order of its bits.</summary>
    internal static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>The local cell index of a recorded foot.</summary>
    internal static int CellOf(ushort foot) => foot & (BlockCount - 1);

    /// <summary>Whether a recorded foot has open water before its side <paramref name="side"/> (<see cref="Sides"/>).</summary>
    internal static bool HasSide(ushort foot, int side) => (foot >> (SideShift + side) & 1) != 0;

    /// <summary>
    /// The foot in the cell (<paramref name="idx"/> locally, <paramref name="pIdx"/> in the snapshot), or 0 when it is none:
    /// moving water that comes no further down, with a side where either still water stands beside a falling column or the
    /// air over still water begins. Water that lands on bare ground has only its own skirt round it, which is not still.
    /// </summary>
    internal static ushort At(ushort[] padded, byte[] paddedState, int pIdx, int idx)
    {
        if (!IsMoving(padded[pIdx], paddedState[pIdx])) return 0;
        int up = ChunkFaceTables.FaceNeighborDelta[4], under = pIdx + ChunkFaceTables.FaceNeighborDelta[5];
        if (IsMoving(padded[under], paddedState[under])) return 0;

        var falling = FluidState.IsFalling(paddedState[pIdx]);
        var sides = 0;
        for (var side = 0; side < Sides.Length; side++)
        {
            var beside = pIdx + Sides[side].X * PaddedSq + Sides[side].Z;
            var surface = IsOpen(padded[beside]) ? beside - up : falling && IsOpen(padded[beside + up]) ? beside : -1;
            if (surface >= 0 && IsFlat(padded[surface], paddedState[surface])) sides |= 1 << side;
        }

        return sides == 0 ? (ushort)0 : (ushort)(idx | sides << SideShift);
    }

    /// <summary>Whether a cell is flat water, which foams where other water comes down on it: a source, a submerged plant's
    /// cell, or the laid stream of a sky island, whose cells all carry a level.</summary>
    internal static bool IsFlat(ushort id, byte state) =>
        BlockType.HoldsFluid(id) && (!BlockType.IsFluid(id)
                                     || BlockType.IsWater(id) && (FluidState.IsSource(state)
                                                                  || BlockType.IsFrayingFluid(id) && !FluidState.IsFalling(state)));

    /// <summary>Whether a cell is water on its way: a falling column or a flowing level.</summary>
    internal static bool IsMoving(ushort id, byte state) =>
        BlockType.IsFluid(id) && BlockType.IsWater(id) && !FluidState.IsSource(state)
        && (FluidState.IsFalling(state) || !BlockType.IsFrayingFluid(id));

    private static bool IsOpen(ushort id) => !BlockType.HoldsFluid(id) && !BlockType.Occludes(id);
}
