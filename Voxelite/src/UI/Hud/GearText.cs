using System;
using System.Collections.Generic;
using System.Globalization;
using VoxelEngine.Items;
using VoxelEngine.Player.Climate;

namespace VoxelEngine.UI.Hud;

/// <summary>The words of gear: one stat change as a line, and a stat sum as the lines of the equipment card (GL-free).</summary>
public static class GearText
{
    /// <summary>A stat's display name.</summary>
    public static string Label(GearStat stat) => stat switch
    {
        GearStat.Armor => "Armor",
        GearStat.MaxHealth => "Max health",
        GearStat.MaxMana => "Max mana",
        GearStat.ManaRegen => "Mana regen",
        GearStat.MoveSpeed => "Move speed",
        GearStat.MiningSpeed => "Mining speed",
        GearStat.AttackSpeed => "Attack speed",
        GearStat.UndeadDamage => "Damage vs undead",
        GearStat.HealthRegen => "Health/s",
        GearStat.Healing => "Healing from bandages and food",
        GearStat.WoundedDamage => "Damage the lower your health",
        _ => "Damage",
    };

    /// <summary>One stat change as a tooltip line: "+30 Max health", "+10% Move speed", "Armor 4".</summary>
    public static string Line(GearModifier modifier) => Line(modifier.Stat, modifier.Value);

    /// <summary>One stat and its amount as a line; flat stats are whole points, health regeneration points a second
    /// ("+0.4 Health/s"), the rest percentages.</summary>
    public static string Line(GearStat stat, float value)
    {
        if (stat == GearStat.Armor)
            return $"Armor {Amount(stat, value)}";
        if (stat == GearStat.WoundedDamage) return $"Up to {Amount(stat, value)} {Label(stat)}";
        return $"{Amount(stat, value)} {Label(stat)}";
    }

    /// <summary>A stat's amount alone, as <see cref="Line(GearStat, float)"/> writes it: "+30", "+10%", armor "4".</summary>
    public static string Amount(GearStat stat, float value)
    {
        if (stat == GearStat.Armor) return value.ToString("0", CultureInfo.InvariantCulture);
        var sign = value >= 0f ? "+" : "-";
        var amount = stat == GearStat.HealthRegen
            ? System.Math.Abs(value).ToString("0.0#", CultureInfo.InvariantCulture)
            : GearStats.IsFlat(stat)
            ? System.Math.Abs(value).ToString("0", CultureInfo.InvariantCulture)
            : $"{System.Math.Abs(value * 100f).ToString("0", CultureInfo.InvariantCulture)}%";
        return sign + amount;
    }

    /// <summary>The tooltip line of a unique piece with a bonus (<see cref="GearInfo.Unique"/>): how it stacks.</summary>
    public const string UniqueLine = "Unique: doesn't stack with other trinkets";

    /// <summary>A passive as a tooltip line: "On hit: burning (50%)".</summary>
    public static string Passive(GearPassive passive)
    {
        var trigger = passive.Trigger switch
        {
            PassiveTrigger.OnHit => "On hit",
            PassiveTrigger.OnDamaged => "When hurt",
            _ => $"Under {passive.Below * 100f:0}% health",
        };
        var chance = passive.Chance < 1f ? $" ({passive.Chance * 100f:0}%)" : "";
        return $"{trigger}: {passive.Effect}{chance}";
    }

    /// <summary>What a piece or the worn set holds off of the climate, as lines: "Warmth 25%", "Cooling 100%", and the
    /// deep heat's share in brackets where it differs ("Cooling 100% (50% in hell and the volcano)"); none when it
    /// protects against nothing.</summary>
    public static List<string> ClimateLines(in ClimateProtection climate)
    {
        var lines = new List<string>();
        if (climate.Warmth > 0f) lines.Add($"Warmth {Percent(climate.Warmth)}");
        if (climate.Cooling <= 0f && climate.DeepCooling <= 0f) return lines;
        lines.Add(MathF.Abs(climate.Cooling - climate.DeepCooling) < 1e-3f
            ? $"Cooling {Percent(climate.Cooling)}"
            : $"Cooling {Percent(climate.Cooling)} ({Percent(climate.DeepCooling)} in hell and the volcano)");
        return lines;
    }

    /// <summary>How far gloves hold off the burn of hot things, or boots that of hot ground: "Stops 80% of the burn of hot
    /// items".</summary>
    public static string HeatproofLine(GearSlot slot, float share)
    {
        var what = slot == GearSlot.Feet ? "ground" : "items";
        if (share < 1f) return $"Stops {Percent(share)} of the burn of hot {what}";
        return slot == GearSlot.Feet ? "Hot ground does not burn you" : "Hot items do not burn you";
    }

    /// <summary>What gloves add to a bare hand, as lines: the punch's share ("Bare fists: +3 damage, +1 vs undead,
    /// burning (20%)") and the block share as a part of the hand's own ("Bare hand on blocks: +15% damage"); none
    /// without a profile.</summary>
    public static List<string> FistLines(FistProfile? fists)
    {
        var lines = new List<string>();
        if (fists == null) return lines;
        var parts = new List<string>();
        if (fists.Damage > 0) parts.Add($"+{fists.Damage} damage");
        if (fists.UndeadDamage > 0) parts.Add($"+{fists.UndeadDamage} vs undead");
        foreach (var onHit in fists.OnHit)
            parts.Add(onHit.Chance < 1f ? $"{onHit.Effect} ({Percent(onHit.Chance)})" : onHit.Effect);
        if (parts.Count > 0) lines.Add("Bare fists: " + string.Join(", ", parts));
        if (fists.BlockDamage > 0f)
            lines.Add($"Bare hand on blocks: +{Percent(fists.BlockDamage / Interaction.Mining.DefaultBlockDamage)} damage");
        return lines;
    }

    /// <summary>What a grappling hook does, as lines: its reach ("Reach 24 blocks") and, for one that strikes, its blow
    /// ("Tip: 4 damage, poison (3 s)"); none without a profile.</summary>
    public static List<string> GrappleLines(GrappleProfile? hook)
    {
        var lines = new List<string>();
        if (hook == null) return lines;
        lines.Add($"Reach {hook.Reach.ToString("0", CultureInfo.InvariantCulture)} blocks");
        if (hook.Strike is { } strike)
            lines.Add($"Tip: {strike.Damage} damage, {strike.Effect} ({strike.Seconds.ToString("0.#", CultureInfo.InvariantCulture)} s)");
        return lines;
    }

    /// <summary>How a glider flies, as one line ("Glides 14 blocks/s, falling 2.4", a parachute "Falls 3 blocks/s, steered at
    /// 7"); none without a profile.</summary>
    public static List<string> GlideLines(GlideProfile? wing) => wing == null ? []
        : wing.Parachute ? [string.Create(CultureInfo.InvariantCulture, $"Falls {wing.Sink:0.#} blocks/s, steered at {wing.Speed:0.#}")]
        : [string.Create(CultureInfo.InvariantCulture, $"Glides {wing.Speed:0.#} blocks/s, falling {wing.Sink:0.#}")];

    private static string Percent(float share) => $"{(share * 100f).ToString("0", CultureInfo.InvariantCulture)}%";

    /// <summary>The non-zero stats of a sum as lines, armor first.</summary>
    public static List<string> Lines(in GearStats stats)
    {
        var lines = new List<string>();
        if (stats.Armor != 0) lines.Add(Line(GearStat.Armor, stats.Armor));
        if (stats.MaxHealth != 0) lines.Add(Line(GearStat.MaxHealth, stats.MaxHealth));
        if (stats.MaxMana != 0) lines.Add(Line(GearStat.MaxMana, stats.MaxMana));
        if (stats.ManaRegen != 0f) lines.Add(Line(GearStat.ManaRegen, stats.ManaRegen));
        if (stats.MoveSpeed != 0f) lines.Add(Line(GearStat.MoveSpeed, stats.MoveSpeed));
        if (stats.MiningSpeed != 0f) lines.Add(Line(GearStat.MiningSpeed, stats.MiningSpeed));
        if (stats.AttackSpeed != 0f) lines.Add(Line(GearStat.AttackSpeed, stats.AttackSpeed));
        if (stats.AttackDamage != 0f) lines.Add(Line(GearStat.AttackDamage, stats.AttackDamage));
        if (stats.UndeadDamage != 0f) lines.Add(Line(GearStat.UndeadDamage, stats.UndeadDamage));
        if (stats.HealthRegen != 0f) lines.Add(Line(GearStat.HealthRegen, stats.HealthRegen));
        if (stats.Healing != 0f) lines.Add(Line(GearStat.Healing, stats.Healing));
        if (stats.WoundedDamage != 0f) lines.Add(Line(GearStat.WoundedDamage, stats.WoundedDamage));
        return lines;
    }
}
