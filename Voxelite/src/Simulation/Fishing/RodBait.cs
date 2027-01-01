using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// The bait put on a fishing rod's hook, carried on the rod's own <see cref="ItemStack"/>: <see cref="Count"/> of the
/// item <see cref="BaitId"/> (0 and 0 for a bare hook). Equipping moves every bait of that kind out of the inventory onto
/// the rod (<see cref="RodBaiting"/>); each fish landed eats one.
/// </summary>
public readonly record struct RodBait(ushort BaitId, int Count)
{
    /// <summary>Whether the hook holds any bait.</summary>
    public bool IsBaited => BaitId != 0 && Count > 0;

    /// <summary>The bait on <paramref name="stack"/>'s hook, a bare hook for a stack that is no rod or has none.</summary>
    public static RodBait Of(ItemStack? stack) => stack?.Get<RodBait>() ?? default;

    /// <summary>The selected rod's stack in <paramref name="inventory"/>, or null when the main hand holds no rod.</summary>
    public static ItemStack? HeldRod(Inventory inventory) =>
        inventory.HeldItem is { Rod: not null } && inventory.GetToolStack(inventory.SelectedToolInstance) is { } stack
            && stack.Item.Rod != null ? stack : null;

    /// <summary>What a bait of <paramref name="id"/> does on a hook, or null when it is no bait.</summary>
    public static BaitProfile? ProfileOf(ushort id) => id == 0 ? null : ItemRegistry.TryGet(id)?.Bait;
}
