using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// The save form of the arcana stack components, for <see cref="InventorySaveCodec"/>: a staff's bound circles
/// (<see cref="StaffCirclesComponent"/>, <c>StaffData.Circles</c>) and a partly filled orb's gas
/// (<see cref="OrbFillComponent"/>, <c>ToolData.Orb</c>). Both are null in the save when there is nothing to write.
/// </summary>
internal static class ArcanaStackCodec
{
    /// <summary>Each slot's circle text, or null when the staff holds no circle.</summary>
    internal static List<string?>? ExportCircles(in StaffCirclesComponent circles)
    {
        if (circles.Length == 0) return null;
        var list = new List<string?>(circles.Length);
        for (var i = 0; i < circles.Length; i++) list.Add(circles.CircleAt(i)?.ToText());
        return list;
    }

    /// <summary>
    /// The saved circles back on <paramref name="stack"/>, each only when the staff still holds circles, has the slot,
    /// knows its aspects and allows it (<see cref="StaffArcanaLimits.Check"/>); anything else goes to
    /// <paramref name="dropped"/>.
    /// </summary>
    internal static void ImportCircles(ItemStack stack, StaffItem staff, List<string?>? saved, string? name,
        List<string> dropped)
    {
        if (saved == null) return;
        var circles = default(StaffCirclesComponent);
        for (var i = 0; i < saved.Count; i++)
        {
            if (saved[i] is not { } text) continue;
            if (staff.Arcana is not { } limits || !limits.HasSlot(i) || !SpellCircle.TryParse(text, out var circle)
                || limits.Check(circle) != CircleVerdict.Ok)
            {
                dropped.Add($"{name} spell circle {i + 1} ({text})");
                continue;
            }
            circles = circles.With(i, circle);
        }
        if (circles.Length > 0) stack.Set(circles);
    }

    /// <summary>A partly filled orb's gas, or null for any other stack.</summary>
    internal static PlayerSaveData.OrbFillData? ExportFill(ItemStack stack) =>
        stack.Has<OrbFillComponent>() && stack.Get<OrbFillComponent>() is var fill
            ? new PlayerSaveData.OrbFillData { Aspect = fill.Aspect?.Id, Amount = fill.Amount }
            : null;

    /// <summary>
    /// The saved gas back on a partly filled orb: only on a partial orb item, with an aspect this run knows (or none),
    /// clamped to the orb's capacity; anything else goes to <paramref name="dropped"/>.
    /// </summary>
    internal static void ImportFill(ItemStack stack, PlayerSaveData.OrbFillData? saved, List<string> dropped)
    {
        if (saved == null) return;
        var tier = TierOfPartial(stack.Item.SourceName);
        ArcanaAspect? aspect = null;
        if (tier == 0 || (saved.Aspect != null && (aspect = ArcanaRegistry.TryGet(saved.Aspect)) == null))
        {
            dropped.Add($"{stack.Item.SourceName} gas {saved.Aspect}");
            return;
        }
        var amount = aspect == null ? 0 : System.Math.Clamp(saved.Amount, 0, OrbItem.Capacity(tier));
        stack.Set(new OrbFillComponent(aspect, amount));
    }

    // 1 or 2 for a partial orb's item name, 0 for anything else
    private static int TierOfPartial(string itemName) =>
        itemName == OrbItem.PartialItemName(1) ? 1 : itemName == OrbItem.PartialItemName(2) ? 2 : 0;
}
