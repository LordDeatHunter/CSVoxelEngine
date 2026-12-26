using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>One pool of quicksand a worm's glob left: its center on the sand and the seconds it has left.</summary>
public readonly record struct QuicksandPool(Vector3 Center, float Left)
{
    /// <summary>How much of it is there, 0..1: it soaks in over its last second.</summary>
    public float Strength => MathUtils.Clamp01(Left);
}
