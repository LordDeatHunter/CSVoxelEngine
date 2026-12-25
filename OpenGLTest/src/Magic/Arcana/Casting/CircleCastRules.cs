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

    /// <summary>Everything but the pace and the price: the held staff, the slot (the selected one) and its compiled circle,
    /// read as that staff casts it (<see cref="StaffArcanaLimits.Favor"/>).</summary>
    public static CastVerdict Prepare(Inventory inventory, int slot, out StaffItem? staff, out SpellReading? reading)
    {
        reading = null;
        if (!HeldStaff.TryGet(inventory, out staff, out var stack)) return CastVerdict.NoStaff;
        if (slot < 0 || slot >= staff.Slots || slot != stack.Get<StaffComponent>().Selected) return CastVerdict.WrongSlot;
        if (stack.Get<StaffCirclesComponent>().CircleAt(slot) is not { } circle) return CastVerdict.Unbound;
        if (!CircleCompiler.TryCompile(circle, out reading, out _) || !float.IsFinite(reading.Cost))
            return CastVerdict.InvalidRecipe;
        reading = staff.Arcana?.Favor(reading) ?? reading;
        return CastVerdict.Cast;
    }

    /// <summary>The least time between two deliveries of <paramref name="reading"/>; a self cast
    /// (<paramref name="onSelf"/>) is one cast even of a held form, and keeps the cast cooldown.</summary>
    public static float IntervalSeconds(SpellReading reading, bool onSelf = false) => reading.Held && !onSelf
        ? SpellConfig.ChannelTickSeconds * SpellConfig.ChannelPaceShare
        : SpellConfig.CastCooldownSeconds;

    /// <summary>The mana one delivery of <paramref name="reading"/> takes: a tick's share of a held form's cost a
    /// second, else (and for a self cast, <paramref name="onSelf"/>) the whole cost; 0 when it is paid with health.</summary>
    public static float ManaFor(SpellReading reading, bool onSelf = false) =>
        reading.Held && !onSelf ? reading.ManaCost * SpellConfig.ChannelTickSeconds : reading.ManaCost;

    /// <summary>The health one delivery takes, in whole points (at least 1 when it is paid with health at all); a self
    /// cast takes the whole cost, like <see cref="ManaFor"/>.</summary>
    public static int HealthFor(SpellReading reading, bool onSelf = false)
    {
        if (!reading.PaysWithHealth) return 0;
        var cost = reading.Held && !onSelf ? reading.HealthCost * SpellConfig.ChannelTickSeconds : reading.HealthCost;
        return Math.Max(1, (int)MathF.Round(cost, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Judges a cast of <paramref name="slot"/> for <paramref name="player"/> at <paramref name="now"/>. With
    /// <paramref name="spend"/> the price is taken (free in creative); without it (a client's prediction) the pools
    /// are only checked. On <see cref="CastVerdict.Cast"/> the pace is marked and <paramref name="cast"/> describes
    /// the cast; any other verdict changes nothing. A <paramref name="charge"/> (0..1 of a full one) is cut to what
    /// the caster can pay for, and the cast is of the reading that charge makes (<see cref="SpellCharge.Charged"/>).
    /// A cast <paramref name="onSelf"/> (sneak + right-click) is judged the same way, as one cast even of a held form.
    /// </summary>
    public static CastVerdict TryCast(PlayerContext player, int slot, CastPacing pacing, double now,
        double slackSeconds, bool spend, out CircleCast cast, float charge = 0f, bool onSelf = false)
    {
        cast = default;
        var verdict = Prepare(player.Inventory, slot, out var staff, out var plain);
        if (verdict != CastVerdict.Cast) return verdict;
        if (!pacing.IsReady(now, slackSeconds, IntervalSeconds(plain!, onSelf))) return CastVerdict.Cooldown;
        if (player.Health is not { } health) return CastVerdict.NoMana;
        charge = SpellCharge.Affordable(plain!, health, player.IsCreative, charge);
        var reading = SpellCharge.Charged(plain!, charge);
        if (!Pay(health, reading, player.IsCreative, spend, onSelf))
            return reading.PaysWithHealth ? CastVerdict.NoHealth : CastVerdict.NoMana;

        pacing.Mark(now, reading.Held && !onSelf);
        cast = new CircleCast(player, staff!, slot, reading, player.Eye, player.Forward, pacing.Continued)
        {
            Charge = charge,
            OnSelf = onSelf,
        };
        return CastVerdict.Cast;
    }

    // Mana through the pool's own rule; blood only while it leaves the caster alive
    private static bool Pay(PlayerHealth health, SpellReading reading, bool creative, bool spend, bool onSelf)
    {
        if (!reading.PaysWithHealth)
        {
            var mana = ManaFor(reading, onSelf);
            return spend ? health.Mana.TrySpend(mana, creative) : creative || health.Mana.Current >= mana;
        }
        if (creative) return true;
        var blood = HealthFor(reading, onSelf);
        if (health.Health <= blood) return false;
        if (spend) health.TakeDamage(blood, DamageSource.Magic, ArcanaConfig.BloodDeathMessage);
        return true;
    }
}
