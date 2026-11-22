using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic;

/// <summary>
/// The pure judgement of one cast, GL-free and shared by singleplayer, a client's prediction and a
/// server's replay. The rules run in a fixed order: a staff in hand, the slot it has selected, that slot
/// bound, its parts known, the design valid with a finite cost, the caster's pacing, then the mana. The
/// mana is spent last, so every refusal leaves the pool and the pacing as they were.
/// </summary>
internal static class CastRules
{
    /// <summary>
    /// Everything but the pacing and the mana: the held staff, the slot (in range and the selected one),
    /// its binding, its parts and the compiled design. <paramref name="design"/> is null on an early
    /// refusal.
    /// </summary>
    public static CastVerdict Prepare(Inventory inventory, int slot, out StaffItem? staff, out SpellDesign? design,
        out SpellStats stats)
    {
        design = null;
        stats = default;
        if (!HeldStaff.TryGet(inventory, out staff, out var stack)) return CastVerdict.NoStaff;

        var component = stack.Get<StaffComponent>();
        if (slot < 0 || slot >= staff.Slots || slot != component.Selected) return CastVerdict.WrongSlot;
        if (!component.IsBound(slot)) return CastVerdict.Unbound;
        if (!SpellDesign.TryParse(component.PartsAt(slot), out var parsed, out _)) return CastVerdict.UnknownPart;

        design = parsed;
        stats = parsed.Compile(staff.AllowedTags, staff.MaxStages, staff.ReagentSockets);
        return !stats.IsValid || !float.IsFinite(stats.Cost) ? CastVerdict.InvalidRecipe : CastVerdict.Cast;
    }

    /// <summary>
    /// Judges a cast of <paramref name="slot"/> for <paramref name="player"/> at <paramref name="now"/>.
    /// With <paramref name="spend"/> the mana is billed through <see cref="PlayerMana.TrySpend"/> (free in
    /// creative); without it (a client's prediction) the pool is only checked. What is billed is one delivery
    /// (<see cref="SpellStats.TickCost"/>) and the pace is the spell's own (<see cref="SpellStats.IntervalSeconds"/>),
    /// so a held channeled spell is delivered every tick and drains its cost a second. On <see cref="CastVerdict.Cast"/>
    /// the pacing is marked and <paramref name="cast"/> describes the cast; any other verdict changes nothing.
    /// </summary>
    public static CastVerdict TryCast(PlayerContext player, int slot, CastPacing pacing, double now,
        double slackSeconds, bool spend, out SpellCast cast)
    {
        cast = default;
        var verdict = Prepare(player.Inventory, slot, out var staff, out var design, out var stats);
        if (verdict != CastVerdict.Cast) return verdict;
        if (!pacing.IsReady(now, slackSeconds, stats.IntervalSeconds)) return CastVerdict.Cooldown;
        if (player.Health is not { } health) return CastVerdict.NoMana;

        var cost = stats.TickCost;
        var paid = spend
            ? health.Mana.TrySpend(cost, player.IsCreative)
            : player.IsCreative || health.Mana.Current >= cost;
        if (!paid) return CastVerdict.NoMana;

        pacing.Mark(now, stats.Channeled);
        cast = new SpellCast(player, staff!, slot, design!, stats, player.Eye, player.Forward, pacing.Continued);
        return CastVerdict.Cast;
    }
}
