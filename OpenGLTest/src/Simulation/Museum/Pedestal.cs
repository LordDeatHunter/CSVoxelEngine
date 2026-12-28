using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Fossils;

namespace VoxelEngine.Simulation.Museum;

/// <summary>One museum pedestal as its cells had it when it was read: where it stands, the dinosaur it is locked to (null for
/// an empty one) and a bit for each part that is on it.</summary>
public readonly record struct Pedestal(BlockType Type, Vector3 Anchor, int Facing, FossilSkeleton? Skeleton, int Bones)
{
    /// <summary>What its block says of it.</summary>
    public PedestalProfile Profile => Type.Pedestal!;

    /// <summary>The far corners of its space.</summary>
    public (Vector3 Min, Vector3 Max) Bounds => Profile.BoundsAt(Type, Anchor, Facing);

    /// <summary>Whether it is the same pedestal, whatever stands on it.</summary>
    public bool IsSameAs(Pedestal other) => Anchor == other.Anchor && Type == other.Type && Facing == other.Facing;

    /// <summary>The items on it, one for each part.</summary>
    public List<ushort> Parts()
    {
        List<ushort> parts = [];
        if (Skeleton == null) return parts;
        for (var i = 0; i < Skeleton.Parts.Length; i++)
            if ((Bones & (1 << i)) != 0)
                parts.Add(Skeleton.Parts[i]);
        return parts;
    }
}
