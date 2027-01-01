using System.Numerics;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>One cell of the slab that seals a burial chamber (<see cref="BurialChamber.SlabCells"/>): where it is, its row
/// from the floor up and the block it is cut from.</summary>
internal readonly record struct SlabCell(int X, int Y, int Z, int Row, ushort Block)
{
    internal Vector3 Center => new(X + 0.5f, Y + 0.5f, Z + 0.5f);
}
