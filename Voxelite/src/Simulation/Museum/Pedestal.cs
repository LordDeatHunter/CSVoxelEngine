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

    /// <summary>Why the fossil part <paramref name="part"/> cannot go on it, in words for the player, or null when it can.
    /// The one rule for the click, the preview and the crosshair's X.</summary>
    public string? RefusalOf(ushort part)
    {
        var skeleton = FossilRegistry.OfPart(part)!;
        if (skeleton.PedestalId != Type.Id) return $"This bone goes on a {BlockType.ById[skeleton.PedestalId]!.DisplayName}";
        if (Skeleton == null) return null;
        if (Skeleton != skeleton) return $"This pedestal holds a {Skeleton.Name}";
        return (Bones & skeleton.BitOf(part)) != 0 ? "This bone is already in its place" : null;
    }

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
