using System;
using System.Collections.Generic;
using VoxelEngine.Player.Climate;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// Sums the stats of worn gear (GL-free): each piece's fixed modifiers, the modifiers it rolled, and the bonuses of
/// every set whose worn piece count reaches them, clamped to what the game allows. The rolls of one stat worn on
/// several pieces stack with falloff and a cap (<see cref="StackRolls"/>), so a hand of rolled rings never stacks into
/// a runaway bonus.
/// </summary>
public static class GearStatsCalculator
{
    /// <summary>The clamped stat sum of the given worn stacks (non-gear stacks add nothing).</summary>
    public static GearStats Compute(IEnumerable<ItemStack> worn)
    {
        var total = GearStats.None;
        Dictionary<string, int>? sets = null;
        Dictionary<GearStat, List<float>>? rolls = null;
        foreach (var stack in worn)
        {
            if (stack.Item is not GearItem gear) continue;
            foreach (var modifier in gear.Info.Modifiers)
                total = total.With(modifier.Stat, modifier.Value);
            if (stack.Has<ModifiersComponent>())
                foreach (var modifier in stack.Get<ModifiersComponent>().Modifiers)
                {
                    rolls ??= new Dictionary<GearStat, List<float>>();
                    if (!rolls.TryGetValue(modifier.Stat, out var values)) rolls[modifier.Stat] = values = [];
                    values.Add(modifier.Value);
                }
            if (gear.Info.SetName is { } setName && GearSlots.CountsForSets(gear.Info.Slot))
            {
                sets ??= new Dictionary<string, int>(StringComparer.Ordinal);
                sets[setName] = sets.GetValueOrDefault(setName) + 1;
            }
        }

        if (sets != null)
            foreach (var (setName, count) in sets)
            {
                if (!GearSetRegistry.TryGet(setName, out var set)) continue;
                foreach (var bonus in set.Bonuses)
                    if (count >= bonus.Pieces)
                        foreach (var modifier in bonus.Modifiers)
                            total = total.With(modifier.Stat, modifier.Value);
            }

        if (rolls != null)
            foreach (var (stat, values) in rolls)
                total = total.With(stat, StackRolls(stat, values));
        return total.Clamped();
    }

    /// <summary>
    /// What the rolls of <paramref name="stat"/> on several worn pieces add together: the biggest counts whole, the next
    /// <see cref="GearConfig.RollStackFalloff"/> of itself, the next that squared, and so on, never past the
    /// stat's <see cref="GearRoller.RolledCap"/>. A negative roll counts whole. Sorts <paramref name="values"/>.
    /// </summary>
    public static float StackRolls(GearStat stat, List<float> values)
    {
        values.Sort(static (a, b) => b.CompareTo(a));
        var sum = 0f;
        var weight = 1f;
        foreach (var value in values)
        {
            if (value <= 0f)
            {
                sum += value;
                continue;
            }
            sum += value * weight;
            weight *= GearConfig.RollStackFalloff;
        }
        return MathF.Min(sum, GearRoller.RolledCap(stat));
    }

    /// <summary>The abilities the given worn stacks grant together: the union of each worn piece's own (rolled
    /// modifiers and sets grant none).</summary>
    public static GearAbility Abilities(IEnumerable<ItemStack> worn)
    {
        var abilities = GearAbility.None;
        foreach (var stack in worn)
            if (stack.Item is GearItem gear)
                abilities |= gear.Info.Abilities;
        return abilities;
    }

    /// <summary>What the given worn stacks hold off of the climate together: each share summed over the pieces, clamped
    /// to 0..1 (rolled modifiers and sets add none).</summary>
    public static ClimateProtection Climate(IEnumerable<ItemStack> worn)
    {
        var total = ClimateProtection.None;
        foreach (var stack in worn)
            if (stack.Item is GearItem { Info.Climate: var c })
                total = total.Plus(c.Warmth, c.Cooling, c.DeepCooling);
        return total;
    }

    /// <summary>The rarity of one gear instance: what it rolled, else its item's own.</summary>
    public static Rarity RarityOf(ItemStack stack) =>
        stack.Has<ModifiersComponent>() ? stack.Get<ModifiersComponent>().Rarity : stack.Item.Rarity;

    /// <summary>How many pieces of a set are worn (distinct pieces, counted from <paramref name="worn"/>).</summary>
    public static int WornCount(GearSet set, IEnumerable<ItemStack> worn)
    {
        var count = 0;
        foreach (var stack in worn)
            if (stack.Item is GearItem { Info.SetName: { } name } g && name == set.Name && GearSlots.CountsForSets(g.Info.Slot))
                count++;
        return count;
    }
}
