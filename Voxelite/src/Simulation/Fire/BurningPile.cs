using System.Collections.Generic;

namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// The fire of one lit branch pile: its top stick burns, and a stick laid on it burns first, so the ones it covered keep
/// the time they had left (and stay as charred as they were) until they are the top again. GL-free, main thread only.
/// </summary>
internal sealed class BurningPile(float left, float full)
{
    /// <summary>A stick below the top that has burned already: its index from the floor and its burn time.</summary>
    internal readonly record struct Scorched(int Stick, float Left, float Full);

    /// <summary>Seconds left on the burning top stick, and the seconds it burns in all.</summary>
    internal float Left { get; set; } = left;
    internal float Full { get; private set; } = full;

    /// <summary>The sticks the pile held when last seen; 0 until its cell is first read.</summary>
    internal int Sticks { get; set; }

    /// <summary>The covered sticks that have burned, lowest first.</summary>
    internal List<Scorched> Covered { get; } = [];

    /// <summary>Follows the pile to <paramref name="sticks"/> sticks: a new top stick starts fresh, and one that comes
    /// back to the top goes on from where it was.</summary>
    internal void Fit(int sticks)
    {
        var before = Sticks;
        Sticks = sticks;
        if (before == 0 || sticks == before) return;
        if (sticks > before)
        {
            Covered.Add(new Scorched(before - 1, Left, Full));
            Left = Full = CampfireManager.BurnSeconds;
            return;
        }

        Covered.RemoveAll(stick => stick.Stick >= sticks);
        Left = Full = CampfireManager.BurnSeconds;
        if (Covered.Count == 0 || Covered[^1].Stick != sticks - 1) return;
        (_, Left, Full) = Covered[^1];
        Covered.RemoveAt(Covered.Count - 1);
    }

    /// <summary>Seconds the whole pile still burns, holding <paramref name="sticks"/> sticks.</summary>
    internal float SecondsLeft(int sticks)
    {
        var seconds = Left + (sticks - 1 - Covered.Count) * CampfireManager.BurnSeconds;
        foreach (var stick in Covered) seconds += stick.Left;
        return seconds;
    }

    /// <summary>How far through its burn a stick is, 0 fresh .. 1 burnt through.</summary>
    internal static float Charred(float left, float full) => full > 0f ? 1f - MathUtils.Clamp01(left / full) : 1f;
}
