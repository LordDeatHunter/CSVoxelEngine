using System;
using System.Collections.Generic;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Items;

/// <summary>The outcome of one roll: the component to put on the stack and the name it earned.</summary>
public readonly record struct RolledGear(ModifiersComponent Modifiers, string Name);

/// <summary>
/// Rolls the modifiers of loot gear, a pure function of the piece, its rarity and a seed (GL-free), so a ruin
/// chest that rolls from the hash of its cell gives the same piece on every machine. A common roll adds nothing; each
/// tier above adds one more modifier (<see cref="GearConfig.ModifiersPerRarity"/>), picked among the stats that suit
/// the slot (the percent damage and attack speed rarest, <see cref="GearConfig.DamageRollWeight"/>), with a value
/// scaled by the rarity. Rolls stay small: an accessory rolls <see cref="GearConfig.AccessoryRollShare"/> of what an
/// armor piece does, and every modifier after the first <see cref="GearConfig.SecondaryRollShare"/> of its range. The
/// piece is named after its first roll with a prefix and, from rare up, a suffix for its second.
/// </summary>
public static class GearRoller
{
    /// <summary>Stats any piece may roll, by slot; accessories roll the rest of the vocabulary.</summary>
    private static readonly GearStat[] ArmorPool =
        [GearStat.Armor, GearStat.MaxHealth, GearStat.MoveSpeed, GearStat.MiningSpeed, GearStat.AttackDamage, GearStat.MaxMana];

    private static readonly GearStat[] AccessoryPool =
        [GearStat.MaxHealth, GearStat.MaxMana, GearStat.ManaRegen, GearStat.MoveSpeed, GearStat.MiningSpeed,
            GearStat.AttackSpeed, GearStat.AttackDamage];

    /// <summary>The largest value a modifier of this stat can have on a piece of <paramref name="slot"/>, a first roll's
    /// top range at the top rarity; what a save restore (and so an old save's rolls, a chest's and a client's copy)
    /// clamps to.</summary>
    public static float MaxModifierValue(GearStat stat, GearSlot slot) =>
        RoundValue(stat, Range(stat).High * RarityScale(Rarity.Legendary) * SlotShare(slot));

    // How much a rarity scales a roll: 0.8 at common, 1.6 at legendary
    private static float RarityScale(Rarity rarity) => 0.6f + 0.2f * ((int)rarity + 1);

    // An accessory (or a grappling hook) rolls a share of an armor piece's values
    private static float SlotShare(GearSlot slot) => RollsAsAccessory(slot) ? GearConfig.AccessoryRollShare : 1f;

    // What is no armor rolls an accessory's stats, and an accessory's share of them
    private static bool RollsAsAccessory(GearSlot slot) => slot is GearSlot.Accessory or GearSlot.Grapple or GearSlot.Glider;

    // How often a stat is picked against the others: the percent damage and attack speed rarest
    private static int Weight(GearStat stat) =>
        stat is GearStat.AttackDamage or GearStat.AttackSpeed ? GearConfig.DamageRollWeight : GearConfig.CommonStatRollWeight;

    // The one rounding a rolled value gets: whole points for the flat stats, hundredths for the fractions, never below
    // the least step, so no roll reads as nothing
    private static float RoundValue(GearStat stat, float value) =>
        GearStats.IsFlat(stat) ? MathF.Max(1f, MathF.Round(value)) : MathF.Max(0.01f, MathF.Round(value * 100f) / 100f);

    /// <summary>The most the rolls of <paramref name="stat"/> worn together add, however many pieces carry it (what
    /// <see cref="GearStatsCalculator"/> holds the falloff sum to).</summary>
    public static float RolledCap(GearStat stat) => stat switch
    {
        GearStat.Armor => GearConfig.RolledArmorCap,
        GearStat.MaxHealth => GearConfig.RolledMaxHealthCap,
        GearStat.MaxMana => GearConfig.RolledMaxManaCap,
        GearStat.AttackDamage => GearConfig.RolledAttackDamageCap,
        GearStat.AttackSpeed => GearConfig.RolledAttackSpeedCap,
        GearStat.MoveSpeed => GearConfig.RolledMoveSpeedCap,
        _ => GearConfig.RolledOtherFactorCap,
    };

    /// <summary>Rolls <paramref name="gear"/> at <paramref name="rarity"/> from <paramref name="seed"/>.</summary>
    public static RolledGear Roll(GearItem gear, Rarity rarity, ulong seed)
    {
        var count = GearConfig.ModifiersPerRarity[(int)rarity];
        var rng = new SplitMix64(seed ^ ((ulong)gear.Id * 0x9E3779B97F4A7C15UL));
        var slot = gear.Info.Slot;
        var pool = new List<GearStat>(RollsAsAccessory(slot) ? AccessoryPool : ArmorPool);
        var rolled = new List<GearModifier>(count);
        for (var i = 0; i < count && pool.Count > 0; i++)
        {
            var stat = Pick(pool, rng);
            pool.Remove(stat);
            var share = SlotShare(slot) * (i == 0 ? 1f : GearConfig.SecondaryRollShare);
            rolled.Add(new GearModifier(stat, ValueFor(stat, rarity, share, rng)));
        }
        return new RolledGear(new ModifiersComponent(rarity, rolled.ToArray()), NameFor(gear, rolled, rarity));
    }

    // A stat from the pool, each weighted by how common it is
    private static GearStat Pick(List<GearStat> pool, SplitMix64 rng)
    {
        var total = 0;
        foreach (var stat in pool) total += Weight(stat);
        var roll = rng.NextInt(total);
        foreach (var stat in pool)
        {
            roll -= Weight(stat);
            if (roll < 0) return stat;
        }
        return pool[^1];
    }

    // A value from the stat's range, scaled up with rarity and by the piece's share (its slot, a secondary roll)
    private static float ValueFor(GearStat stat, Rarity rarity, float share, SplitMix64 rng)
    {
        var (low, high) = Range(stat);
        var value = low + (high - low) * rng.NextFloat();
        return RoundValue(stat, value * RarityScale(rarity) * share);
    }

    // A first roll's range on an armor piece at the middle rarity
    private static (float Low, float High) Range(GearStat stat) => stat switch
    {
        GearStat.Armor => (1f, 3f),
        GearStat.MaxHealth => (4f, 10f),
        GearStat.MaxMana => (6f, 16f),
        GearStat.ManaRegen => (0.03f, 0.08f),
        GearStat.MoveSpeed => (0.02f, 0.05f),
        GearStat.MiningSpeed => (0.04f, 0.1f),
        GearStat.UndeadDamage => (0.03f, 0.08f),
        _ => (0.02f, 0.052f),
    };

    private static string NameFor(GearItem gear, List<GearModifier> rolled, Rarity rarity)
    {
        if (rolled.Count == 0) return gear.Name;
        var name = $"{Prefix(rolled[0].Stat)} {gear.Name}";
        return rolled.Count >= 2 && rarity >= Rarity.Rare ? $"{name} {Suffix(rolled[1].Stat)}" : name;
    }

    private static string Prefix(GearStat stat) => stat switch
    {
        GearStat.Armor => "Sturdy",
        GearStat.MaxHealth => "Hardy",
        GearStat.MaxMana => "Arcane",
        GearStat.ManaRegen => "Flowing",
        GearStat.MoveSpeed => "Swift",
        GearStat.MiningSpeed => "Delving",
        GearStat.AttackSpeed => "Quick",
        GearStat.UndeadDamage => "Hallowed",
        _ => "Fierce",
    };

    private static string Suffix(GearStat stat) => stat switch
    {
        GearStat.Armor => "of the Bulwark",
        GearStat.MaxHealth => "of the Bear",
        GearStat.MaxMana => "of the Magus",
        GearStat.ManaRegen => "of the Spring",
        GearStat.MoveSpeed => "of the Hare",
        GearStat.MiningSpeed => "of the Miner",
        GearStat.AttackSpeed => "of the Viper",
        GearStat.UndeadDamage => "of the Dawn",
        _ => "of the Wolf",
    };
}
