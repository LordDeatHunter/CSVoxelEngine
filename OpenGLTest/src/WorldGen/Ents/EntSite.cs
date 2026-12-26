using System.Numerics;

namespace VoxelEngine.WorldGen.Ents;

/// <summary>Where one forest ent stands asleep, as its cell's hash and its ground decided it (<see cref="EntSites"/>).</summary>
/// <param name="CellX">Its ent cell, which it is remembered by once it is slain.</param>
/// <param name="CellZ">Its ent cell.</param>
/// <param name="X">Its trunk's column.</param>
/// <param name="Z">Its trunk's column.</param>
/// <param name="Ground">The world y of the ground block it stands on.</param>
/// <param name="Turn">How many quarter turns it stands turned by.</param>
public sealed record EntSite(int CellX, int CellZ, int X, int Z, int Ground, int Turn)
{
    /// <summary>The middle of the trunk's foot.</summary>
    public Vector3 Feet => new(X + 0.5f, Ground + 1f, Z + 0.5f);

    /// <summary>The yaw it sleeps at: a whole number of quarter turns, so its trunk and leaves lie on the block grid.</summary>
    public float Yaw => Turn * MathUtils.ToRadians(90f);

    /// <summary>The unit step its face looks along on x and z (a model faces -z at yaw 0).</summary>
    public (int X, int Z) Front => (Turn & 3) switch
    {
        0 => (0, -1),
        1 => (-1, 0),
        2 => (0, 1),
        _ => (1, 0),
    };
}
