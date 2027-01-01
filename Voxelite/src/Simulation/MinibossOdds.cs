using System;

namespace VoxelEngine.Simulation;

/// <summary>
/// The world's counter behind a miniboss that comes instead of an ordinary mob (a dire boar for a boar, a T-rex for a
/// dinosaur): how many of the ordinary ones players have killed since the last one. The higher it is, the likelier the next
/// natural spawn is the miniboss (<see cref="Chance"/>), under the same miniboss rules as any other
/// (<see cref="Entities.MobCaps.AllowsMiniboss"/>). Kept by <see cref="WildlifeManager"/> on the authoritative side alone and
/// saved with the entities. GL-free.
/// </summary>
/// <param name="cap">What the chance rises toward and never passes.</param>
/// <param name="halfKills">The kills after which it is half of the cap.</param>
public sealed class MinibossOdds(float cap, float halfKills)
{
    /// <summary>The ordinary ones killed by players since the count last started over.</summary>
    public int Kills { get; private set; }

    /// <summary>The chance that a natural spawn is the miniboss: 0 with no kills, rising ever more slowly toward the
    /// cap.</summary>
    public float Chance => cap * Kills / (Kills + halfKills);

    /// <summary>A player killed an ordinary one.</summary>
    public void NoteKill()
    {
        if (Kills < int.MaxValue) Kills++;
    }

    /// <summary>The count starts over.</summary>
    public void Reset() => Kills = 0;

    /// <summary>Takes a saved count (anything below zero reads as none).</summary>
    public void Restore(int kills) => Kills = Math.Max(0, kills);
}
