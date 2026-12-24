using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// The Codex Arcana in a hand, GL-free: which items are the book (their use is <see cref="ItemUseAction.Codex"/>) and
/// whether a player holds one in the main hand, the one rule the input, the HUD, the pose and the server's judgement
/// of a scan all ask.
/// </summary>
public static class HeldBook
{
    /// <summary>Whether <paramref name="item"/> is the book.</summary>
    public static bool Is(Item? item) => item?.UseAction == ItemUseAction.Codex;

    /// <summary>Whether item <paramref name="id"/> is the book.</summary>
    public static bool Is(ushort id) => id != 0 && Is(ItemRegistry.TryGet(id));

    /// <summary>Whether the book is in <paramref name="inventory"/>'s main hand.</summary>
    public static bool IsHeld(Inventory inventory) =>
        Is(inventory.SelectedBlockId) && (inventory.SelectedCount > 0 || inventory.SelectedToolInstance > 0);
}
