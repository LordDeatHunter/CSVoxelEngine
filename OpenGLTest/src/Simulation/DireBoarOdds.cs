using System;

namespace VoxelEngine.Simulation;

/// <summary>
/// The world's dire boar counter: how many regular boars players have killed since a dire boar last died. The higher it is,
/// the likelier a natural boar spawn turns into a dire boar (<see cref="Chance"/>), under the same miniboss rules as any
/// other. Kept by <see cref="WildlifeManager"/> on the authoritative side alone and saved with the entities. GL-free.
/// </summary>
public sealed class DireBoarOdds
{
    /// <summary>Regular boars killed by players since the last dire boar died.</summary>
    public int Kills { get; private set; }

    /// <summary>The chance that a natural boar spawn is a dire boar: 0 with no kills, rising ever more slowly toward
    /// <see cref="WildlifeConfig.DireBoarOddsCap"/>.</summary>
    public float Chance => WildlifeConfig.DireBoarOddsCap * Kills / (Kills + WildlifeConfig.DireBoarOddsHalfKills);

    /// <summary>A player killed a regular boar.</summary>
    public void NoteBoarKill()
    {
        if (Kills < int.MaxValue) Kills++;
    }

    /// <summary>A dire boar died, whoever killed it: the count starts over.</summary>
    public void Reset() => Kills = 0;

    /// <summary>Takes a saved count (anything below zero reads as none).</summary>
    public void Restore(int kills) => Kills = Math.Max(0, kills);
}
