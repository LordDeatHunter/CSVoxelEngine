using System.Numerics;

namespace VoxelEngine.Effects.Garden;

/// <summary>One cell of a <see cref="GardenGateShow"/>: its world cell, the block drawn there and its ring round the
/// heart (<see cref="GardenWither.RingOf"/>).</summary>
internal readonly record struct GardenShowCell(int X, int Y, int Z, ushort Block, int Ring)
{
    internal Vector3 Center => new(X + 0.5f, Y + 0.5f, Z + 0.5f);
}
