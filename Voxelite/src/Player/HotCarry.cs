using System;
using VoxelEngine.Config;
using VoxelEngine.Content;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Player;

/// <summary>
/// What carrying hot things costs (GL-free): every different hot thing in the hotbar or the offhand burns, a hot metal
/// (<see cref="HotMetals"/>) or a vessel with molten metal in it and no handle to carry it by, a stack no more than a single piece. The backpack never
/// burns. Worn gloves hold off their <see cref="Items.GearInfo.Heatproof"/> share.
/// </summary>
public static class HotCarry
{
    /// <summary>The tooltip line of a full crucible.</summary>
    public const string BurnLine = "Burns you while it is on the hotbar";

    /// <summary>What a player reads as they start to burn.</summary>
    public const string Warning = "It burns your hands: cool hot metal in water, or wear gloves";

    /// <summary>Whether a hand on this id (and its <paramref name="stack"/>, for a vessel) burns.</summary>
    public static bool IsHot(ushort id, ItemStack? stack)
    {
        if (HotMetals.IsHot(id)) return true;
        if (stack?.Item is not { CrucibleCapacityMl: > 0, CrucibleHandle: false }) return false;
        foreach (var metal in stack.Get<CrucibleComponent>().Metals)
            if (metal.MoltenMl > 0 && ContentRegistry.MoltenMaterialById(metal.MaterialId) is { Hot: true }) return true;
        return false;
    }

    /// <summary>How many hot things <paramref name="inventory"/> carries in reach of the hands. One thing shown in two slots
    /// counts once.</summary>
    public static int Count(Inventory inventory)
    {
        var count = 0;
        for (var i = 0; i <= Inventory.OffhandIndex; i++)
            if (IsHotSlot(inventory, i) && !ShownBefore(inventory, i)) count++;
        return count;
    }

    /// <summary>The damage a second of <paramref name="hotThings"/> through gloves holding off <paramref name="heatproof"/>
    /// (0..1) of it.</summary>
    public static float DamagePerSecond(int hotThings, float heatproof) =>
        MathF.Min(HeatConfig.CarryDamageCapPerSecond, hotThings * HeatConfig.CarryDamagePerSecond)
        * (1f - MathUtils.Clamp01(heatproof));

    private static bool IsHotSlot(Inventory inventory, int slot)
    {
        var id = inventory.IdAt(slot);
        if (id == 0 || inventory.CountAt(slot) <= 0) return false;
        var instance = inventory.ToolInstanceAt(slot);
        return IsHot(id, instance == 0 ? null : inventory.GetToolStack(instance));
    }

    private static bool ShownBefore(Inventory inventory, int slot)
    {
        for (var i = 0; i < slot; i++)
            if (inventory.IdAt(i) == inventory.IdAt(slot) && inventory.ToolInstanceAt(i) == inventory.ToolInstanceAt(slot)) return true;
        return false;
    }
}
