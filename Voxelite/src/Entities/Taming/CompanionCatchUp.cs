using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player.Riding;
using VoxelEngine.Saves;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// Keeps a companion (<see cref="TameSpec.Companion"/>) from being lost: one told to follow turns up on free ground beside
/// its owner when it is further off than <see cref="CompanionConfig.CatchUpBlocks"/> or has not made it back into its
/// roaming range for <see cref="CompanionConfig.StrandedSeconds"/>, and one set aside with the ground it stood on
/// (<see cref="WorldPersistence.Park"/>) is called back by its owner alone, wherever they are. With no free ground there
/// (its owner flies or swims) it waits and tries again. Authoritative side; main thread only.
/// </summary>
internal sealed class CompanionCatchUp
{
    private readonly Dictionary<Animal, float> _stranded = new();
    private readonly List<Animal> _gone = [];
    private float _retry;

    /// <summary>Brings the companions set aside of the player keyed by the name back at a point
    /// (<see cref="WorldPersistence.RecallParked"/>), or null where nothing is ever set aside.</summary>
    internal Func<string, Vector3, List<(Animal Animal, Vector3 Was)>>? Recall { get; set; }

    /// <summary>One frame over <paramref name="animals"/>.</summary>
    internal void Update(float deltaTime, IReadOnlyList<Animal> animals, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        _retry -= deltaTime;
        var look = _retry <= 0f;
        if (look) _retry = CompanionConfig.CatchUpRetrySeconds;
        Forget(animals);
        for (var i = 0; i < animals.Count; i++)
        {
            var pet = animals[i];
            if (!pet.IsUndying || pet.IsDying || pet.Bond!.Staying) continue;
            if (PetFollow.OwnerOf(pet.Bond, pet.Position, targets) is not { } owner || !PetRoam.IsOutOfRange(pet, owner)
                && MathF.Abs(pet.Position.Y - owner.Eye.Y) <= CompanionConfig.RoamBlocks)
            {
                _stranded.Remove(pet);
                continue;
            }
            var waited = _stranded[pet] = _stranded.GetValueOrDefault(pet) + deltaTime;
            if (look && (waited >= CompanionConfig.StrandedSeconds
                         || Vector3.Distance(pet.Position, owner.Eye) > CompanionConfig.CatchUpBlocks)
                && TrySpot(pet, owner, chunks, out var spot))
            {
                pet.TeleportTo(spot);
                _stranded.Remove(pet);
            }
        }
        if (look) RecallAll(targets, chunks);
    }

    // Those set aside come back one owner at a time, onto ground checked before any of them is taken out of the wait
    private void RecallAll(IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        if (Recall == null) return;
        for (var i = 0; i < targets.Count; i++)
        {
            var owner = targets[i];
            if (owner.IsDead || !StandingSpot.TryFind(PetFetching.FeetOf(owner), CompanionConfig.CatchUpSpotBlocks, Vector3.Zero,
                    SmallBody, chunks, out var spot)) continue;
            foreach (var (animal, _) in Recall(owner.Name, spot))
                animal.TeleportTo(TrySpot(animal, owner, chunks, out var own) ? own : spot);
        }
    }

    // The body the ground is checked for before a companion exists to be measured
    private static readonly Vector3 SmallBody = new(0.3f, 0.3f, 0.3f);

    private static bool TrySpot(Animal pet, IMobTarget owner, ChunkManager chunks, out Vector3 spot) =>
        StandingSpot.TryFind(PetFetching.FeetOf(owner), CompanionConfig.CatchUpSpotBlocks, pet.Position - owner.Eye,
            new Vector3(pet.BodyHalfExtent, pet.BodyHalfHeight, pet.BodyHalfExtent), chunks, out spot);

    // A pet that left the world is no key to keep
    private void Forget(IReadOnlyList<Animal> animals)
    {
        if (_stranded.Count == 0) return;
        _gone.Clear();
        foreach (var pet in _stranded.Keys)
        {
            var here = false;
            for (var i = 0; i < animals.Count && !here; i++) here = ReferenceEquals(animals[i], pet);
            if (!here) _gone.Add(pet);
        }
        foreach (var pet in _gone) _stranded.Remove(pet);
    }
}
