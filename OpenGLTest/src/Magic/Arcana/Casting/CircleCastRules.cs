using System;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The pure judgement of one cast of a spell circle, GL-free and shared by singleplayer, a client's prediction and a
/// server's replay; the circle twin of <see cref="CastRules"/>, with the same verdicts in the same order: a staff in
/// hand, the slot it has selected, a circle bound there that compiles, the caster's pace, then the price. A held form
/// is paced by the channel tick and bills one tick of its cost a second; any other form keeps the cast cooldown and
/// bills its whole cost. The price is mana, or health for a spell that holds blood
/// (<see cref="SpellReading.PaysWithHealth"/>), which is refused when it would kill. It is taken last, so every
/// refusal leaves the pools and the pace as they were. Nothing is rolled: a circle never fizzles.
/// </summary>
internal static class CircleCastRules
{
    /// <summary>Whether <paramref name="slot"/> of the staff in hand holds a spell circle (and so is cast as one).</summary>
    public static bool HoldsCircle(Inventory inventory, int slot) =>
        HeldStaff.TryGet(inventory, out _, out var stack) && stack.Get<StaffCirclesComponent>().CircleAt(slot) != null;

    /// <summary>The reading of the circle in the selected slot of the staff in hand; null without one.</summary>
    public static SpellReading? Ready(Inventory inventory) =>
        Prepare(inventory, HeldStaff.SelectedSlot(inventory), out _, out var reading) == CastVerdict.Cast ? reading : null;

    /// <summary>Everything but the pace and the price: the held staff, the slot (the selected one) and its compiled circle.</summary>
    public static CastVerdict Prepare(Inventory inventory, int slot, out StaffItem? staff, out SpellReading? reading)
    {
        reading = null;
        if (!HeldStaff.TryGet(inventory, out staff, out var stack)) return CastVerdict.NoStaff;
        if (slot < 0 || slot >= staff.Slots || slot != stack.Get<StaffComponent>().Selected) return CastVerdict.WrongSlot;
        if (stack.Get<StaffCirclesComponent>().CircleAt(slot) is not { } circle) return CastVerdict.Unbound;
        return CircleCompiler.TryCompile(circle, out reading, out _) && float.IsFinite(reading.Cost)
            ? CastVerdict.Cast
            : CastVerdict.InvalidRecipe;
    }

    /// <summary>The least time between two deliveries of <paramref name="reading"/>.</summary>
    public static float IntervalSeconds(SpellReading reading) => reading.Held
        ? SpellConfig.ChannelTickSeconds * SpellConfig.ChannelPaceShare
        : SpellConfig.CastCooldownSeconds;

    /// <summary>The mana one delivery of <paramref name="reading"/> takes: a tick's share of a held form's cost a
    /// second, else the whole cost; 0 when it is paid with health.</summary>
    public static float ManaFor(SpellReading reading) =>
        reading.Held ? reading.ManaCost * SpellConfig.ChannelTickSeconds : reading.ManaCost;

    /// <summary>The health one delivery takes, in whole points (at least 1 when it is paid with health at all).</summary>
    public static int HealthFor(SpellReading reading)
    {
        if (!reading.PaysWithHealth) return 0;
        var cost = reading.Held ? reading.HealthCost * SpellConfig.ChannelTickSeconds : reading.HealthCost;
        return Math.Max(1, (int)MathF.Round(cost, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Judges a cast of <paramref name="slot"/> for <paramref name="player"/> at <paramref name="now"/>. With
    /// <paramref name="spend"/> the price is taken (free in creative); without it (a client's prediction) the pools
    /// are only checked. On <see cref="CastVerdict.Cast"/> the pace is marked and <paramref name="cast"/> describes
    /// the cast; any other verdict changes nothing. A <paramref name="charge"/> (0..1 of a full one) is cut to what
    /// the caster can pay for, and the cast is of the reading that charge makes (<see cref="SpellCharge.Charged"/>).
    /// </summary>
    public static CastVerdict TryCast(PlayerContext player, int slot, CastPacing pacing, double now,
        double slackSeconds, bool spend, out CircleCast cast, float charge = 0f)
    {
        cast = default;
        var verdict = Prepare(player.Inventory, slot, out var staff, out var plain);
        if (verdict != CastVerdict.Cast) return verdict;
        if (!pacing.IsReady(now, slackSeconds, IntervalSeconds(plain!))) return CastVerdict.Cooldown;
        if (player.Health is not { } health) return CastVerdict.NoMana;
        charge = SpellCharge.Affordable(plain!, health, player.IsCreative, charge);
        var reading = SpellCharge.Charged(plain!, charge);
        if (!Pay(health, reading, player.IsCreative, spend)) return reading.PaysWithHealth ? CastVerdict.NoHealth : CastVerdict.NoMana;

        pacing.Mark(now, reading.Held);
        cast = new CircleCast(player, staff!, slot, reading, player.Eye, player.Forward, pacing.Continued) { Charge = charge };
        return CastVerdict.Cast;
    }

    // Mana through the pool's own rule; blood only while it leaves the caster alive
    private static bool Pay(PlayerHealth health, SpellReading reading, bool creative, bool spend)
    {
        if (!reading.PaysWithHealth)
        {
            var mana = ManaFor(reading);
            return spend ? health.Mana.TrySpend(mana, creative) : creative || health.Mana.Current >= mana;
        }
        if (creative) return true;
        var blood = HealthFor(reading);
        if (health.Health <= blood) return false;
        if (spend) health.TakeDamage(blood, DamageSource.Magic, ArcanaConfig.BloodDeathMessage);
        return true;
    }
}
