using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Data;
using VoxelEngine.Electricity;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Simulation.Lanterns;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The hover tooltip's lines, GL-free: the display name, what the thing is (a block, a tool, a
/// plain pickup), its description when its JSON has one, and whichever of the item's own numbers it actually has — tool power and hit
/// pace, block and entity damage, a bow's full-draw damage, durability left, fuel seconds, a crucible's capacity and metals, a staff's tier and bound spells, the spell parts a scroll teaches (which is
/// how the hint scroll shows its example combo). Any item's title takes its rarity's color
/// (<see cref="RarityStyle"/>), and <see cref="Hover"/> packs the lines with that rarity for the box. A slice of
/// the UI work (U-1); the panel that draws these lives in <see cref="HudRenderer.DrawTooltip"/>.
/// </summary>
public static class ItemTooltip
{
    /// <summary>The lines for an id, with the stack when one is hovered (its durability left).</summary>
    public static List<string> Lines(ushort id, ItemStack? stack) => Lines(id, stack, null, out _);

    /// <summary>The tooltip for an id hovered at <paramref name="anchor"/> (window pixels): its lines and colors, and
    /// the rarity (<see cref="Rarities.Of"/>) that dresses the box.</summary>
    public static HoverTooltip Hover(Vector2 anchor, ushort id, ItemStack? stack, Equipment? worn) =>
        new(anchor, Lines(id, stack, worn, out var colors), colors, Rarities.Of(id, stack),
            BarFraction(id, stack));

    // A lantern's fuel left, a battery's charge, or how full a crucible is; null for an item with no bar
    private static float? BarFraction(ushort id, ItemStack? stack)
    {
        if (LanternState.IsLantern(id)) return LanternState.Of(stack)?.Fraction ?? 0f;
        if (BatteryCharges.ProfileOf(id) is { } battery) return BatteryCharges.Of(stack) / battery.Capacity;
        if (ItemRegistry.TryGet(id) is not { CrucibleCapacityMl: > 0 } vessel) return null;
        var contents = stack?.Get<CrucibleComponent>() ?? LiquidVessels.FreshContents(vessel);
        return MathUtils.Clamp01(contents.TotalMl / (float)vessel.CrucibleCapacityMl);
    }

    /// <summary>
    /// The lines for an id, and the colors of the lines that are not plain: <paramref name="colors"/> maps a line index
    /// to its color (the title takes its rarity's, a set's active bonus is green and an inactive one dim); a line not in
    /// it is drawn in the default. <paramref name="worn"/> is the wearer's equipment, which set progress counts.
    /// </summary>
    public static List<string> Lines(ushort id, ItemStack? stack, Equipment? worn, out Dictionary<int, Rgba> colors)
    {
        colors = new Dictionary<int, Rgba>();
        var lines = new List<string> { stack?.ResolvedName ?? Inventory.DisplayName(id) };
        var rarity = Rarities.Of(id, stack);
        var style = RarityStyle.Of(rarity);
        if (style.HasChrome) colors[0] = style.Color;

        if (BlockType.ById[id] is { } block)
        {
            lines.Add("Block");
            AddDescription(lines, colors, block.Description);
            if (block.Lantern)
            {
                var fuel = LanternState.Of(stack);
                lines.Add(fuel?.Endless == true ? "Everfuel" : $"Fuel {fuel?.Remaining ?? 0f:0.#} s");
            }
            if (block.Electric is { } electric) ElectricText.AddLines(lines, electric, stack);
            if (block.Barrel is { } barrel) lines.Add($"Holds {barrel.CapacityMl} ml");
            if (stack != null && stack.Has<BarrelContents>() && BlockType.ById[block.FilledFormOf]?.Barrel is { } carried)
                lines.AddRange(BarrelReadout.Lines(stack.Get<BarrelContents>(), carried));
            lines.Add($"Hardness {block.Hardness:0.#}");
            if (block.MiningTools.Count > 0) lines.Add($"Best tool: {ToolList(block.MiningTools)}");
            if (block.LightEmission > 0) lines.Add($"Light {block.LightEmission}");
            if (block.StackMax >= 2) lines.Add($"Stacks to {block.StackMax}");
            return lines;
        }

        if (ItemRegistry.TryGet(id) is not { } item) return lines;
        // Above Common the kind line names the rarity ("Rare Tool"); gear overwrites it with rarity and slot
        var kind = item.IsTool ? "Tool" : "Item";
        lines.Add(style.HasChrome ? $"{Rarities.Label(rarity)} {kind}" : kind);
        AddDescription(lines, colors, item.Description);
        if (item.Wire is { } wire) ElectricText.AddLines(lines, wire);
        AddMiningLines(lines, item);
        if (item.EntityDamage > Mining.DefaultEntityDamage) lines.Add($"Damage {item.EntityDamage}");
        if (Combat.UnusualReach(item) is { } range)
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Range {range:0.0}"));
        if (item.Bow is { } bow) lines.Add(BowDamageLine(bow));
        if (item.MaxDurability > 0)
        {
            var left = stack?.Get<DurabilityComponent>().UsesLeft ?? item.MaxDurability;
            lines.Add($"Durability {left}/{item.MaxDurability}");
        }
        if (item.FuelSeconds > 0) lines.Add($"Fuel {item.FuelSeconds:0.#} s");
        if (item.CrucibleCapacityMl > 0)
            AddCrucibleLines(lines, item.CrucibleCapacityMl, stack?.Get<CrucibleComponent>() ?? LiquidVessels.FreshContents(item));
        // A hot metal's own description says it already
        if (!HotMetals.IsHot(id) && HotCarry.IsHot(id, stack)) lines.Add(HotCarry.BurnLine);
        if (item is StaffItem staff)
        {
            lines.Add($"Staff tier {staff.Tier}   {stack?.Get<StaffComponent>().BoundCount ?? 0}/{staff.Slots} spells");
            if (staff.Arcana is { Favorite: not null } arcana)
                lines.Add($"Favors {SpellText.Favorite(arcana)}: {1f - ArcanaConfig.FavoriteCostFactor:P0} cheaper, "
                          + $"{ArcanaConfig.FavoritePowerFactor - 1f:P0} stronger");
        }
        if (item is RestoreManaItem draught)
            lines.Add($"Restores {draught.Restores:P0} mana");
        if (item is DrinkItem { Profile: var drink })
            lines.Add($"{StatusEffectRegistry.Require(drink.Effect).DisplayName} for {drink.Seconds:0} s");
        if (item is GearItem gear)
            AddGearLines(lines, colors, gear, stack, worn, rarity, style);
        return lines;
    }

    // The description sits right under the kind line (which gear rewrites in place), in its own quieter tint
    // A tool's mining numbers count only on the blocks it is a right tool for (Mining.IsRightTool), so they show only
    // under the kinds it is one of; an item that is the right tool for nothing (a hoe) mines like a hand and shows none
    private static void AddMiningLines(List<string> lines, Item item)
    {
        var kinds = Mining.ToolKindsOf(item);
        if (kinds.Count == 0) return;
        lines.Add($"Mines as {ToolList(kinds)}");
        if (item.IsTool)
            lines.Add($"Power {item.ToolPower:0.##}   Hit {MathF.Min(Mining.BlockHitGapMs(item), Mining.DefaultBlockHitGapMs)} ms");
        if (item.BlockDamage > Mining.DefaultBlockDamage) lines.Add($"Block damage {item.BlockDamage:0.##}");
    }

    // A full draw's damage, read off the bow and its ammo: "Damage 10", "Damage 22 x 2" for each arrow of a volley,
    // "Damage 6-8" for a slingshot whose shots differ
    private static string BowDamageLine(BowProfile bow)
    {
        var (least, most) = BowShot.FullDrawDamage(bow);
        var each = most > least ? $"{least:0.#}-{most:0.#}" : $"{least:0.#}";
        return bow.Arrows > 1 ? $"Damage {each} x {bow.Arrows}" : $"Damage {each}";
    }

    // "axe", "blade or axe": tool kinds as a reader says them
    private static string ToolList(IReadOnlyList<string> kinds) => string.Join(" or ", kinds);

    private static void AddDescription(List<string> lines, Dictionary<int, Rgba> colors, string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return;
        colors[lines.Count] = DescriptionTint;
        lines.Add(description.Trim());
    }

    /// <summary>
    /// The rarity and slot (replacing the kind line), what the piece changes (fixed, then rolled in the rarity's
    /// color), the effects it blocks, its climate protection, what gloves add to a bare hand, what a hook or a
    /// glider does, its passives and its set's progress with each bonus.
    /// </summary>
    private static void AddGearLines(List<string> lines, Dictionary<int, Rgba> colors, GearItem gear, ItemStack? stack,
        Equipment? worn, Rarity rarity, RarityStyle style)
    {
        lines[1] = $"{Rarities.Label(rarity)} {GearSlots.Label(gear.Info.Slot)}";
        foreach (var modifier in gear.Info.Modifiers)
            lines.Add(GearText.Line(modifier));
        if (stack != null && stack.Has<ModifiersComponent>())
            foreach (var modifier in stack.Get<ModifiersComponent>().Modifiers)
            {
                colors[lines.Count] = style.Color;
                lines.Add(GearText.Line(modifier));
            }
        if (gear.Info.Immune.Count > 0)
            lines.Add("Immune: " + string.Join(", ", gear.Info.Immune));
        lines.AddRange(GearText.ClimateLines(gear.Info.Climate));
        if (gear.Info.Heatproof > 0f) lines.Add(GearText.HeatproofLine(gear.Info.Slot, gear.Info.Heatproof));
        lines.AddRange(GearText.FistLines(gear.Info.Fists));
        lines.AddRange(GearText.GrappleLines(gear.Info.Grapple));
        lines.AddRange(GearText.GlideLines(gear.Info.Glide));
        foreach (var passive in gear.Info.Passives)
            lines.Add(GearText.Passive(passive));
        foreach (var ability in GearAbilities.All)
            if ((gear.Info.Abilities & ability) != 0)
                lines.Add(GearAbilities.Label(ability));
        if (gear.Info.Unique && gear.Info.HasBonus)
        {
            colors[lines.Count] = TextDim;
            lines.Add(GearText.UniqueLine);
        }
        if (gear.Info.SetName is { } setName && GearSetRegistry.TryGet(setName, out var set))
            AddSetLines(lines, colors, set, worn);
    }

    private static void AddSetLines(List<string> lines, Dictionary<int, Rgba> colors, GearSet set, Equipment? worn)
    {
        var count = worn == null ? 0 : GearStatsCalculator.WornCount(set, worn.Worn());
        colors[lines.Count] = ReadyGreen;
        lines.Add($"{set.DisplayName} set ({count}/{set.Members.Count})");
        foreach (var bonus in set.Bonuses)
        {
            colors[lines.Count] = count >= bonus.Pieces ? ReadyGreen : TextDim;
            lines.Add($"({bonus.Pieces}) " + string.Join(", ", bonus.Modifiers.Select(GearText.Line)));
        }
    }

    /// <summary>The capacity and the vessel's fill, then one line per metal: its molten ml and
    /// what is still solid.</summary>
    private static void AddCrucibleLines(List<string> lines, int capacityMl, CrucibleComponent contents)
    {
        lines.Add(contents.IsEmpty ? $"Holds {capacityMl} ml" : $"Holds {contents.TotalMl}/{capacityMl} ml");
        foreach (var metal in contents.Metals)
        {
            var name = ContentRegistry.MoltenMaterialById(metal.MaterialId)?.DisplayName ?? $"material {metal.MaterialId}";
            lines.Add(metal.PendingMl > 0
                ? $"{name} {metal.MoltenMl} ml + {metal.PendingMl} ml unmelted"
                : $"{name} {metal.MoltenMl} ml");
        }
    }
}
