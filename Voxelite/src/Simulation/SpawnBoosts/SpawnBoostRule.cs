using System;

namespace VoxelEngine.Simulation.SpawnBoosts;

/// <summary>
/// One spawn boost: while a player stands in any of <paramref name="Places"/>, the manager running
/// <paramref name="Kinds"/> takes an extra spawn turn for them around that player every
/// <paramref name="IntervalSeconds"/>, searching the <paramref name="SpawnMinRadiusBlocks"/>..
/// <paramref name="SpawnMaxRadiusBlocks"/> ring (<paramref name="SpawnTries"/> columns) and placing a group of
/// <paramref name="GroupMin"/>..<paramref name="GroupMax"/>, as long as fewer than <paramref name="Headroom"/> of those
/// kinds live within <paramref name="RadiusBlocks"/> of the player (<see cref="HasRoom"/>). A boosted spawn fills that
/// headroom instead of the global natural budgets (<c>MobCaps</c>), so it neither eats nor is eaten by them; the hard cap
/// still bounds it.
/// </summary>
public sealed record SpawnBoostRule(
    SpawnPlace Places, string[] Kinds, float IntervalSeconds, int Headroom, float RadiusBlocks,
    float SpawnMinRadiusBlocks, float SpawnMaxRadiusBlocks, int SpawnTries, int GroupMin = 1, int GroupMax = 1)
{
    /// <summary>Whether the boost holds for a player standing in <paramref name="place"/>.</summary>
    public bool AppliesAt(SpawnPlace place) => (Places & place) != SpawnPlace.None;

    /// <summary>Whether <paramref name="kind"/> (an entity name) is one of the kinds it boosts.</summary>
    public bool Boosts(string kind) =>
        Array.Exists(Kinds, boosted => string.Equals(boosted, kind, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether another boosted spawn fits around a player who has <paramref name="living"/> of its kinds
    /// within <see cref="RadiusBlocks"/>.</summary>
    public bool HasRoom(int living) => living < Headroom;
}
