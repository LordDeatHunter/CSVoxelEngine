using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// A companion's fetching (<see cref="TameSpec.Companion"/>): it runs to the nearest drop lying about its owner that is
/// anybody's (<see cref="IsWanted"/>), takes the whole drop up (<see cref="ItemDrop.CarryBy"/>, so its count and instance
/// data stay its own) and lays it at its owner's feet, where they collect it like any other. What it lays down is marked
/// (<see cref="ItemDrop.LaidDown"/>) and never fetched again, so a full pack makes no loop. Told to stay, or with its
/// owner gone, it lets go of what it carries where it is. Authoritative side; main thread only.
/// </summary>
internal static class PetFetching
{
    /// <summary>One frame of every companion's errand; <see cref="PetRoam.Goal"/> then walks it there.</summary>
    internal static void Update(float deltaTime, IReadOnlyList<Animal> animals, DropManager drops,
        IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < animals.Count; i++)
        {
            var pet = animals[i];
            if (!pet.IsUndying || pet.IsDying) continue;
            var errand = pet.Bond!.Errand;
            errand.Tick(deltaTime);
            var owner = pet.Bond.Staying ? null : PetFollow.OwnerOf(pet.Bond, pet.Position, targets);
            if (errand.Carried is { } carried) Deliver(pet, errand, carried, owner);
            else if (owner == null) errand.GoFor(null);
            else Seek(pet, errand, owner, animals, drops, targets);
        }
    }

    private static void Deliver(Animal pet, FetchErrand errand, ItemDrop carried, IMobTarget? owner)
    {
        // Somebody else let it go (a save restored, the drop cleared)
        if (!ReferenceEquals(carried.Host, pet))
        {
            errand.Finish();
            return;
        }
        var there = owner != null && IsAtFeet(pet.Position, owner);
        if (owner != null && !there) return;
        carried.Unstick();
        carried.LaidDown = there;
        errand.Finish();
    }

    private static void Seek(Animal pet, FetchErrand errand, IMobTarget owner, IReadOnlyList<Animal> animals,
        DropManager drops, IReadOnlyList<IMobTarget> targets)
    {
        var lying = drops.Drops;
        if (errand.Target is { } target)
        {
            if (!Contains(lying, target) || !IsWanted(target, owner, targets)) errand.GoFor(null);
            else if (Vector3.DistanceSquared(pet.Position, target.Position)
                     <= CompanionConfig.TakeReachBlocks * CompanionConfig.TakeReachBlocks)
            {
                if (target.IsStuck) target.Unstick();
                target.CarryBy(pet, pet.Position + pet.FacingDirection * (pet.BodyHalfExtent + ItemDrop.HalfExtent)
                                    + new Vector3(0f, pet.BodyHalfHeight, 0f));
                errand.TakeUp();
                return;
            }
            else if (errand.Patience <= 0f) errand.GiveUp();
            else return;
        }
        if (errand.Rest > 0f && errand.GivenUp == null) return;

        ItemDrop? nearest = null;
        var nearestSquared = float.PositiveInfinity;
        for (var i = 0; i < lying.Count; i++)
        {
            var drop = lying[i];
            var squared = Vector3.DistanceSquared(drop.Position, pet.Position);
            if (squared >= nearestSquared || ReferenceEquals(drop, errand.GivenUp) || !IsWanted(drop, owner, targets)
                || IsSomebodysErrand(drop, animals)) continue;
            nearest = drop;
            nearestSquared = squared;
        }
        if (nearest != null) errand.GoFor(nearest);
    }

    /// <summary>
    /// Whether a companion of <paramref name="owner"/> may fetch <paramref name="drop"/>: it lies still, loose or stuck in
    /// the ground, may be collected, is a moment old, was not left there on purpose, lies about the owner but out of
    /// their own reach, and near no other player.
    /// </summary>
    internal static bool IsWanted(ItemDrop drop, IMobTarget owner, IReadOnlyList<IMobTarget> targets)
    {
        if (drop.LaidDown || drop.IsAttracted || !drop.IsTakeable || drop.Age < CompanionConfig.FreshSeconds
            || !(drop.IsGrounded || drop.Stick == DropStick.Terrain)) return false;
        var feet = FeetOf(owner);
        if (System.MathF.Abs(drop.Position.Y - feet.Y) > CompanionConfig.FetchHeightBlocks) return false;
        var away = Vector3.Distance(drop.Position, feet);
        if (away is < CompanionConfig.OwnerReachBlocks or > CompanionConfig.FetchRangeBlocks) return false;
        for (var i = 0; i < targets.Count; i++)
            if (!ReferenceEquals(targets[i], owner)
                && Vector3.Distance(targets[i].Eye, drop.Position) < CompanionConfig.OthersReachBlocks) return false;
        return true;
    }

    /// <summary>Where <paramref name="target"/> stands.</summary>
    internal static Vector3 FeetOf(IMobTarget target) => target.Eye with { Y = target.Eye.Y - Camera.EyeHeight };

    // Beside its owner, on about the same height: where a drop let go is inside the reach they collect from
    private static bool IsAtFeet(Vector3 at, IMobTarget owner) =>
        Vector3.DistanceSquared(at, FeetOf(owner)) <= CompanionConfig.DeliverBlocks * CompanionConfig.DeliverBlocks;

    private static bool IsSomebodysErrand(ItemDrop drop, IReadOnlyList<Animal> animals)
    {
        for (var i = 0; i < animals.Count; i++)
            if (animals[i].Bond is { } bond && ReferenceEquals(bond.Errand.Target, drop)) return true;
        return false;
    }

    private static bool Contains(IReadOnlyList<ItemDrop> drops, ItemDrop drop)
    {
        for (var i = 0; i < drops.Count; i++)
            if (ReferenceEquals(drops[i], drop)) return true;
        return false;
    }
}
