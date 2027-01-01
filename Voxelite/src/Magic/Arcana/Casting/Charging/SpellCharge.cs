using System;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Arcana.Casting.Charging;

/// <summary>
/// The rules of charging a spell that is not held, GL-free and shared by singleplayer, a client's prediction and a
/// server: how long a hold makes how much of a full charge (<see cref="LevelOf"/>), what a charge does to a reading
/// (<see cref="Charged"/>: more power, size and reach, and a price that grows at least as fast as the power, so a
/// charge is never a free gain) and how much of it a caster can pay for (<see cref="Affordable"/>).
/// </summary>
internal static class SpellCharge
{
    /// <summary>How much of a full charge a hold of <paramref name="heldSeconds"/> makes, 0..1: nothing up to a
    /// tap's length, then evenly up to the full hold.</summary>
    public static float LevelOf(double heldSeconds) => MathUtils.Clamp01(
        (float)(heldSeconds - SpellChargeConfig.TapSeconds) / (SpellChargeConfig.FullSeconds - SpellChargeConfig.TapSeconds));

    /// <summary>What a charge of <paramref name="level"/> multiplies the price by.</summary>
    public static float CostFactor(float level) => 1f + SpellChargeConfig.CostAtFull * MathUtils.Clamp01(level);

    /// <summary>What a charge of <paramref name="level"/> multiplies the power by.</summary>
    public static float PowerFactor(float level) => 1f + SpellChargeConfig.PowerAtFull * MathUtils.Clamp01(level);

    /// <summary><paramref name="reading"/> as cast at a charge of <paramref name="level"/>; itself for no charge and
    /// for a held form, which cannot be charged.</summary>
    public static SpellReading Charged(SpellReading reading, float level)
    {
        level = MathUtils.Clamp01(level);
        if (level <= 0f || !reading.Chargeable) return reading;
        return reading.Scaled(CostFactor(level), PowerFactor(level), 1f + SpellChargeConfig.ReachAtFull * level,
            1f + SpellChargeConfig.SizeAtFull * level);
    }

    /// <summary>
    /// The most of <paramref name="level"/> the caster can pay for: all of it in creative, else as much as its mana
    /// covers (or, for a spell paid in blood, as much as leaves it alive). 0 when not even the plain cast is covered,
    /// which the cast's own judgement then refuses.
    /// </summary>
    public static float Affordable(SpellReading reading, PlayerHealth health, bool creative, float level)
    {
        level = MathUtils.Clamp01(level);
        if (level <= 0f || creative || !reading.Chargeable) return reading.Chargeable ? level : 0f;
        var plain = reading.PaysWithHealth ? reading.HealthCost : reading.ManaCost;
        if (plain <= 0f) return level;
        // Blood is rounded to whole points and must leave one, so it is budgeted a point short
        var budget = reading.PaysWithHealth ? health.Health - 1.5f : health.Mana.Current;
        var most = (budget / plain - 1f) / SpellChargeConfig.CostAtFull;
        return Math.Clamp(most, 0f, level);
    }
}
