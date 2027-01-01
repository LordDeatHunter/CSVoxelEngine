using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// Food left on the ground for a wild animal that eats there (<see cref="TameSpec.EatsOffGround"/>, the mouse): the nearest
/// drop of its food within <see cref="CompanionConfig.BaitRangeBlocks"/> draws it (<see cref="Animal.Bait"/>), and it eats
/// one of the pile, which calms it as a feeding by hand does (<see cref="Animal.NoteFed"/>) but never tames it: long
/// enough for whoever laid it to walk up. Fright comes first: it bolts from somebody near as ever. Authoritative side;
/// main thread only.
/// </summary>
internal static class GroundBait
{
    /// <summary>One frame: points every such animal at its food and feeds the ones that reached it;
    /// <paramref name="playSound"/> plays the bite.</summary>
    internal static void Update(IReadOnlyList<Animal> animals, DropManager drops, Action<string, Vector3>? playSound)
    {
        for (var i = 0; i < animals.Count; i++)
        {
            var animal = animals[i];
            if (animal.Type.Tame is not { EatsOffGround: true } tame) continue;
            animal.Bait = animal.IsTamed || animal.IsDying || animal.IsSoured || animal.IsFedCalm ? null
                : Nearest(animal, tame, drops.Drops);
            if (animal.Bait is not { } food || Vector3.DistanceSquared(food.Position, animal.Position)
                > CompanionConfig.BaitReachBlocks * CompanionConfig.BaitReachBlocks) continue;
            drops.TakeOne(food);
            animal.Bait = null;
            animal.NoteFed();
            playSound?.Invoke("eat", animal.Position);
        }
    }

    private static ItemDrop? Nearest(Animal animal, TameSpec tame, IReadOnlyList<ItemDrop> drops)
    {
        ItemDrop? nearest = null;
        var nearestSquared = CompanionConfig.BaitRangeBlocks * CompanionConfig.BaitRangeBlocks;
        for (var i = 0; i < drops.Count; i++)
        {
            var drop = drops[i];
            if (!drop.IsGrounded || drop.IsAttracted || !tame.Accepts(drop.BlockId)) continue;
            var squared = Vector3.DistanceSquared(drop.Position, animal.Position);
            if (squared >= nearestSquared) continue;
            nearestSquared = squared;
            nearest = drop;
        }
        return nearest;
    }
}
