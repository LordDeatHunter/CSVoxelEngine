using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// Where a tamed animal goes with nobody to react to: told to stay, nowhere (it stands, or a flyer sits down); else
/// after its owner once they are <see cref="TamingConfig.FollowStartBlocks"/> away, until it is within
/// <see cref="TamingConfig.FollowStopBlocks"/>; and past <see cref="TamingConfig.FollowTeleportBlocks"/> it turns up
/// beside them instead (the manager places it, <see cref="TooFar"/>). GL-free; main thread only.
/// </summary>
public static class PetFollow
{
    /// <summary>The target among <paramref name="targets"/> that owns <paramref name="bond"/> (the nearest one when
    /// several may, a singleplayer pet), or null when its owner is not in play.</summary>
    public static IMobTarget? OwnerOf(TameBond bond, Vector3 at, IReadOnlyList<IMobTarget> targets)
    {
        IMobTarget? best = null;
        var bestSquared = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.IsDead || !bond.IsOwnedBy(target.Name)) continue;
            var distance = Vector3.DistanceSquared(target.Eye, at);
            if (distance >= bestSquared) continue;
            bestSquared = distance;
            best = target;
        }
        return best;
    }

    /// <summary>
    /// The point <paramref name="animal"/> heads for this frame: its owner's feet while it follows and is out of
    /// reach of them (it keeps going until it is close, then stops), null while it stays, has nobody to follow or is
    /// close enough (<see cref="TameBond.Following"/> carries whether it set off, across frames).
    /// </summary>
    public static Vector3? Goal(Animal animal, IMobTarget? owner)
    {
        if (animal.Bond is not { Staying: false } bond) return null;
        if (owner == null)
        {
            bond.Following = false;
            return null;
        }

        var distance = HorizontalDistance(animal.Position, owner.Eye);
        if (distance >= TamingConfig.FollowStartBlocks) bond.Following = true;
        else if (distance <= TamingConfig.FollowStopBlocks) bond.Following = false;
        return bond.Following ? owner.Eye with { Y = owner.Eye.Y - Player.Camera.EyeHeight } : null;
    }

    /// <summary>Whether a following <paramref name="animal"/> is so far from <paramref name="owner"/> that it should
    /// turn up beside them rather than walk.</summary>
    public static bool TooFar(Animal animal, IMobTarget owner) =>
        animal.Bond is { Staying: false } && !owner.IsFlying
        && Vector3.DistanceSquared(animal.Position, owner.Eye)
        > TamingConfig.FollowTeleportBlocks * TamingConfig.FollowTeleportBlocks;

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return System.MathF.Sqrt(dx * dx + dz * dz);
    }
}
