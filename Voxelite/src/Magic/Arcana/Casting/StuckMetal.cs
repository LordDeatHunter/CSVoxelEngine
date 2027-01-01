using System.Runtime.CompilerServices;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// Which mobs have metal stuck in them (the <c>stick</c> trait's mark), on the authoritative side: what a storm or a
/// gravity spell asks to find the mob it is drawn to. The mark is timed on the mob's own age, so it needs no clock and
/// holds no mob alive.
/// </summary>
public static class StuckMetal
{
    private static readonly ConditionalWeakTable<Mob, StrongBox<float>> Until = new();

    /// <summary>Whether <paramref name="mob"/> still has metal stuck in it.</summary>
    public static bool Has(Mob mob) => Until.TryGetValue(mob, out var until) && mob.AgeSeconds < until.Value;

    /// <summary>Seconds the metal in <paramref name="mob"/> still stays; 0 without any.</summary>
    public static float SecondsLeft(Mob mob) =>
        Until.TryGetValue(mob, out var until) && mob.AgeSeconds < until.Value ? until.Value - mob.AgeSeconds : 0f;

    /// <summary>Sticks metal in <paramref name="mob"/> for <paramref name="seconds"/> (a longer mark wins).</summary>
    internal static void Mark(Mob mob, float seconds)
    {
        var until = Until.GetOrCreateValue(mob);
        if (mob.AgeSeconds + seconds > until.Value) until.Value = mob.AgeSeconds + seconds;
    }
}
