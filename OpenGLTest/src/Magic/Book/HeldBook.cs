using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// The Codex Arcana in a hand, GL-free: which items are the book (their use is <see cref="ItemUseAction.Codex"/>) and
/// whether a player holds one in the main hand, the one rule the input, the HUD, the pose and the server's judgement
/// of a scan all ask. The <c>Any</c> questions take the early Field Guide (<see cref="ItemUseAction.FieldGuide"/>) for a
/// book too: it is held, posed and opened the same way, and only scans nothing.
/// </summary>
public static class HeldBook
{
    /// <summary>Whether <paramref name="item"/> is the book.</summary>
    public static bool Is(Item? item) => item?.UseAction == ItemUseAction.Codex;

    /// <summary>Whether item <paramref name="id"/> is the book.</summary>
    public static bool Is(ushort id) => id != 0 && Is(ItemRegistry.TryGet(id));

    /// <summary>Whether <paramref name="item"/> is either book.</summary>
    public static bool IsAny(Item? item) => item?.UseAction is ItemUseAction.Codex or ItemUseAction.FieldGuide;

    /// <summary>Whether item <paramref name="id"/> is either book.</summary>
    public static bool IsAny(ushort id) => id != 0 && IsAny(ItemRegistry.TryGet(id));

    /// <summary>Whether the book is in <paramref name="inventory"/>'s main hand.</summary>
    public static bool IsHeld(Inventory inventory) => Is(inventory.SelectedBlockId) && HoldsSelected(inventory);

    /// <summary>Whether either book is in <paramref name="inventory"/>'s main hand.</summary>
    public static bool IsAnyHeld(Inventory inventory) => IsAny(inventory.SelectedBlockId) && HoldsSelected(inventory);

    /// <summary>Whether either book is in one of <paramref name="inventory"/>'s hands.</summary>
    public static bool IsAnyInHands(Inventory inventory) =>
        IsAnyHeld(inventory) || (inventory.OffhandUsable && IsAny(inventory.OffhandItem));

    private static bool HoldsSelected(Inventory inventory) =>
        inventory.SelectedCount > 0 || inventory.SelectedToolInstance > 0;
}
