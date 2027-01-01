using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// A weapon's, tool's or gear piece's numbers as the bars of its page, GL-free: each is measured against the best the
/// player has come to know of the same kind (an axe against axes, a cap against caps), so a bar tells nothing of what is
/// still to be found.
/// </summary>
public static class GuideStats
{
    private sealed record Measure(string Label, Func<Item, float> Of, Func<float, string> Text);

    private static readonly Measure[] Measures =
    [
        new("Damage", DamageOf, v => Number(v, "0.#")),
        new("Damage/s", item => Mining.IsWeapon(item) ? WeaponPace.DamagePerSecond(item) : 0f, v => Number(v, "0.#")),
        new("Range", item => Combat.UnusualReach(item) ?? 0f, v => Number(v, "0.0")),
        new("Thrown", item => item.ThrowDamage ?? 0f, v => Number(v, "0.#")),
        new("Blast", item => item.Explosive?.Damage ?? 0f, v => Number(v, "0")),
        new("Power", item => Mines(item) ? item.ToolPower : 0f, v => Number(v, "0.##")),
        new("Mining", item => Mines(item) ? item.BlockDamage * 1000f / Mining.BlockHitGapMs(item) : 0f, v => Number(v, "0.#") + "/s"),
        .. Enum.GetValues<GearStat>().Select(stat =>
            new Measure(GearText.Label(stat), item => GearOf(item, stat), v => GearText.Amount(stat, v))),
        new("Durability", item => item.MaxDurability, v => Number(v, "0")),
    ];

    /// <summary>The bars of <paramref name="item"/>; none for a thing that is no equipment.</summary>
    public static List<GuideStat> Of(Item item, Inventory inventory)
    {
        var stats = new List<GuideStat>();
        if (KindOf(item) is not { } kind) return stats;
        var peers = ItemRegistry.All.Where(other => other.Id != item.Id && inventory.Knows(other.Id) && KindOf(other) == kind).ToList();
        foreach (var measure in Measures)
        {
            var value = measure.Of(item);
            if (value <= 0f) continue;
            var best = peers.Select(measure.Of).Append(value).Max();
            stats.Add(new GuideStat(measure.Label, measure.Text(value), value / best));
        }
        return stats;
    }

    /// <summary>What <paramref name="item"/> is compared with: things of the same answer; null for no equipment.</summary>
    public static string? KindOf(Item item)
    {
        if (item is GearItem gear) return "gear " + gear.Info.Slot;
        if (item.Bow != null) return "bow";
        if (Mines(item)) return "tool " + Mining.ToolKindsOf(item)[0];
        if (Mining.IsWeapon(item)) return "weapon";
        if (item.Guard != null) return "shield";
        if (item.IsThrowable) return "thrown";
        // What is left of the things that wear out is compared by what it does: hoes with hoes
        return item.MaxDurability > 0 ? "used " + item.GetType().Name : null;
    }

    private static bool Mines(Item item) => item.IsTool && Mining.ToolKindsOf(item).Count > 0;

    private static float DamageOf(Item item)
    {
        if (item.Bow is { } bow) return BowShot.FullDrawDamage(bow).Most * bow.Arrows;
        return item.EntityDamage > Mining.DefaultEntityDamage ? item.EntityDamage : 0f;
    }

    private static float GearOf(Item item, GearStat stat) =>
        item is GearItem gear ? gear.Info.Modifiers.Where(m => m.Stat == stat).Sum(m => m.Value) : 0f;

    private static string Number(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
