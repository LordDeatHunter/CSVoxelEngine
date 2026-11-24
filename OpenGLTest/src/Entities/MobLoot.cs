using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Loot;
using VoxelEngine.Simulation;

namespace VoxelEngine.Entities;

/// <summary>
/// The loot toss, GL-free: the launch a killed mob's every dropped item gets on top of a drop's own
/// small pop (<see cref="ItemDrop"/>), a random horizontal direction at
/// <see cref="MobConfig.MobLootTossMinSpeed"/>..<see cref="MobConfig.MobLootTossMaxSpeed"/>
/// plus <see cref="MobConfig.MobLootTossLift"/> upward, so the loot arcs out of the body
/// instead of appearing at its feet. The mob managers pass it to <see cref="DropManager.SpawnAt"/>.
/// </summary>
public static class MobLoot
{
    /// <summary>The toss for an <paramref name="angleRoll"/> and a <paramref name="speedRoll"/>, each in
    /// [0, 1): the first picks the horizontal heading, the second the outward speed between the bounds.</summary>
    public static Vector3 Toss(float angleRoll, float speedRoll)
    {
        var angle = angleRoll * MathF.Tau;
        var speed = MathUtils.Lerp(MobConfig.MobLootTossMinSpeed, MobConfig.MobLootTossMaxSpeed,
            MathUtils.Clamp01(speedRoll));
        return new Vector3(MathF.Cos(angle) * speed, MobConfig.MobLootTossLift, MathF.Sin(angle) * speed);
    }

    /// <summary>A toss from two fresh uniform rolls.</summary>
    public static Vector3 RandomToss() => Toss(Random.Shared.NextSingle(), Random.Shared.NextSingle());

    /// <summary>
    /// A dead champion's extra loot (plans/COMBAT.md CB-10), added to <paramref name="into"/> after its kind's own roll:
    /// its own table (<paramref name="own"/>) rolled once more, then the champion tiers' roll for its killer
    /// (<see cref="ChampionLootTiers"/>). Nothing for an ordinary mob.
    /// </summary>
    public static void ChampionExtra(Mob mob, LootTable? own, LootContext context, List<ushort> into)
    {
        if (!mob.IsChampion) return;
        own?.Roll(context, into);
        ChampionLootTiers.Current?.Roll(mob.KillerQuests, context, into, Random.Shared.NextSingle);
    }
}
