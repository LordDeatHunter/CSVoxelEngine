using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// Where a companion goes (<see cref="TameSpec.Companion"/>), in place of <see cref="PetFollow"/>'s walk at heel: to the
/// drop it fetches and back with it (<see cref="PetFetching"/>), back to an owner further off than
/// <see cref="CompanionConfig.RoamBlocks"/>, all at a run, and otherwise wherever it likes round them. Told to stay, or
/// with its owner out of play, it stays put. GL-free; main thread only.
/// </summary>
internal static class PetRoam
{
    /// <summary>The point <paramref name="pet"/> heads for this frame, or null to stand.</summary>
    internal static Vector3? Goal(Animal pet, IMobTarget? owner, float deltaTime, ChunkManager chunks)
    {
        var bond = pet.Bond!;
        bond.Following = bond.Hurrying = false;
        if (bond.Staying || owner == null) return null;

        var feet = PetFetching.FeetOf(owner);
        var errand = bond.Errand;
        Vector3? run = errand.Carried != null ? feet : errand.Target?.Position;
        if (run == null && IsOutOfRange(pet, owner)) run = feet;
        if (run != null)
        {
            bond.Following = bond.Hurrying = true;
            return run;
        }
        pet.WanderAnchor = feet;
        return pet.WanderGoal(1, deltaTime, chunks);
    }

    /// <summary>Whether it is further from <paramref name="owner"/> than it roams (horizontally).</summary>
    internal static bool IsOutOfRange(Animal pet, IMobTarget owner)
    {
        var dx = pet.Position.X - owner.Eye.X;
        var dz = pet.Position.Z - owner.Eye.Z;
        return dx * dx + dz * dz > CompanionConfig.RoamBlocks * CompanionConfig.RoamBlocks;
    }
}
