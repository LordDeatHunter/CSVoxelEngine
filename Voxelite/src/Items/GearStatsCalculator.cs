using System;
using System.Collections.Generic;
using VoxelEngine.Player.Climate;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// Sums the stats of worn gear (GL-free): each piece's fixed modifiers, the modifiers it rolled, and the bonuses of
/// every set whose worn piece count reaches them, clamped to what the game allows. The rolls of one stat worn on
/// several pieces stack with falloff and a cap (<see cref="StackRolls"/>), so a hand of rolled rings never stacks into
/// a runaway bonus. The fixed bonuses of <see cref="GearInfo.Unique"/> pieces (every accessory) do not stack at all: of
/// each stat and climate share, only the strongest unique piece's counts (<see cref="StrongestOnly"/>). What the
/// trinkets add together (that strongest bonus plus their own stacked rolls) then stays within the trinket budget
/// (<see cref="TrinketBudget"/>), so the best four rings with the best rolls lift a kit less than a zone of armor does.
/// </summary>
public static class GearStatsCalculator
{
    /// <summary>The clamped stat sum of the given worn stacks (non-gear stacks add nothing).</summary>
    public static GearStats Compute(IEnumerable<ItemStack> worn)
    {
        var total = GearStats.None;
        Dictionary<string, int>? sets = null;
        Dictionary<GearStat, List<float>>? rolls = null;
        Dictionary<GearStat, List<float>>? trinketRolls = null;
        Dictionary<GearStat, float>? strongest = null;
        foreach (var stack in worn)
        {
            if (stack.Item is not GearItem gear) continue;
            foreach (var modifier in gear.Info.Modifiers)
            {
                if (!gear.Info.Unique)
                {
                    total = total.With(modifier.Stat, modifier.Value);
                    continue;
                }
                strongest ??= new Dictionary<GearStat, float>();
                strongest[modifier.Stat] = strongest.TryGetValue(modifier.Stat, out var prior)
                    ? StrongestOnly(prior, modifier.Value)
                    : modifier.Value;
            }
            if (stack.Has<ModifiersComponent>())
                foreach (var modifier in stack.Get<ModifiersComponent>().Modifiers)
                {
                    ref var into = ref gear.Info.Unique ? ref trinketRolls : ref rolls;
                    into ??= new Dictionary<GearStat, List<float>>();
                    if (!into.TryGetValue(modifier.Stat, out var values)) into[modifier.Stat] = values = [];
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
        if (strongest == null && trinketRolls == null) return total.Clamped();
        foreach (var stat in Enum.GetValues<GearStat>())
        {
            var trinkets = strongest?.GetValueOrDefault(stat) ?? 0f;
            if (trinketRolls != null && trinketRolls.TryGetValue(stat, out var values))
                trinkets += StackRolls(stat, values);
            if (trinkets != 0f) total = total.With(stat, MathF.Min(trinkets, TrinketBudget(stat)));
        }
        return total.Clamped();
    }

    /// <summary>The most every worn trinket (<see cref="GearInfo.Unique"/>) together may add to a stat that decides a
    /// fight, their strongest fixed bonus and their rolls summed: armor, health, regeneration, damage and swing pace
    /// (<see cref="GearConfig"/> trinket budget); other stats have none past their own caps.</summary>
    public static float TrinketBudget(GearStat stat) => stat switch
    {
        GearStat.Armor => GearConfig.TrinketArmorBudget,
        GearStat.MaxHealth => GearConfig.TrinketMaxHealthBudget,
        GearStat.HealthRegen => GearConfig.TrinketHealthRegenBudget,
        GearStat.AttackDamage => GearConfig.TrinketAttackDamageBudget,
        GearStat.AttackSpeed => GearConfig.TrinketAttackSpeedBudget,
        GearStat.WoundedDamage => GearConfig.TrinketWoundedDamageBudget,
        _ => float.MaxValue,
    };

    /// <summary>What two unique pieces' fixed values of one stat or climate share give together: only the stronger
    /// (a bonus is never added to another unique piece's, a copy of itself included).</summary>
    public static float StrongestOnly(float a, float b) => MathF.Max(a, b);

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
    /// to 0..1, the unique pieces adding only the strongest of their shares (rolled modifiers and sets add none).</summary>
    public static ClimateProtection Climate(IEnumerable<ItemStack> worn)
    {
        var total = ClimateProtection.None;
        float warmth = 0f, cooling = 0f, deepCooling = 0f;
        foreach (var stack in worn)
        {
            if (stack.Item is not GearItem { Info: var info }) continue;
            var c = info.Climate;
            if (!info.Unique)
            {
                total = total.Plus(c.Warmth, c.Cooling, c.DeepCooling);
                continue;
            }
            warmth = StrongestOnly(warmth, c.Warmth);
            cooling = StrongestOnly(cooling, c.Cooling);
            deepCooling = StrongestOnly(deepCooling, c.DeepCooling);
        }
        return total.Plus(warmth, cooling, deepCooling);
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
