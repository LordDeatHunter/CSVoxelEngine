using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// <c>/tamed summon</c>: brings every tamed animal of a player's to it, those in play and those set aside far away
/// (<see cref="WorldPersistence.RecallParked"/>), each onto free ground (or, for one that never lands, into free air) of its own around the player. One somebody rides
/// stays with its rider. Authoritative side; main thread only.
/// </summary>
internal sealed class TamedSummon(WildlifeManager wildlife, WorldPersistence persistence, ChunkManager chunks)
{
    // How many stand in one ring around the player before the next starts further out
    private const int PerRing = 8;

    /// <summary>Summons the animals of the player keyed <paramref name="key"/> (<see cref="TameBond.IsOwnedBy"/>) around
    /// <paramref name="feet"/>. Returns how many came; <paramref name="left"/> had no room there and stay where they are.</summary>
    internal int Call(string key, Vector3 feet, out int left)
    {
        left = 0;
        var came = 0;
        // Those already in play first: one recalled below joins the same list
        foreach (var animal in wildlife.Mobs)
        {
            if (animal.Bond is not { } bond || !bond.IsOwnedBy(key) || animal.IsRidden || animal.IsDying || animal.IsDead)
                continue;
            if (Place(animal, feet, came)) came++;
            else left++;
        }

        foreach (var (animal, was) in persistence.RecallParked(key, feet + Vector3.UnitY))
        {
            if (Place(animal, feet, came))
            {
                came++;
                continue;
            }
            // Back over its own ground, where it is set aside again
            animal.TeleportTo(was);
            left++;
        }
        return came;
    }

    private bool Place(Animal animal, Vector3 feet, int index)
    {
        var angle = index * MathF.Tau / PerRing;
        var distance = (animal.BodyHalfWidth + 1f) * (1 + index / PerRing) + 0.5f;
        if (animal.PlaceBeside(feet, new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)), distance, chunks) is not { } spot)
            return false;
        animal.TeleportTo(spot);
        return true;
    }
}
