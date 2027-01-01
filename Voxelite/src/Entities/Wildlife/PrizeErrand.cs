using System;
using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// A thief's errand (<see cref="IItemThief"/>): the dropped item it is after, whether it is within
/// <paramref name="reach"/> of it, and the <paramref name="cooldownSeconds"/> it leaves the next one alone after a
/// theft. Main thread only.
/// </summary>
public sealed class PrizeErrand(float reach, float cooldownSeconds)
{
    private float _cooldown;

    /// <summary>The dropped item the thief is after, or null.</summary>
    public ItemDrop? Prize { get; private set; }

    /// <summary>Whether its last theft is long enough ago for another.</summary>
    public bool Rested => _cooldown <= 0f;

    /// <summary>Counts the cooldown down.</summary>
    public void Tick(float deltaTime) => _cooldown = MathF.Max(0f, _cooldown - deltaTime);

    /// <summary>Sets the thief on <paramref name="drop"/>, or off its errand with null.</summary>
    public void Set(ItemDrop? drop) => Prize = drop;

    /// <summary>Whether a thief at <paramref name="position"/> has its prize in reach.</summary>
    public bool InReach(Vector3 position) =>
        Prize != null && Vector3.DistanceSquared(position, Prize.Position) <= reach * reach;

    /// <summary>The prize is taken: the errand ends and the cooldown starts.</summary>
    public void Finish()
    {
        Prize = null;
        _cooldown = cooldownSeconds;
    }
}
