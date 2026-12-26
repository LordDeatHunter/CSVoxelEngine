using System;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The look-at label's rule, GL-free: what the label under the crosshair reads and how it draws.
/// A block the player has obtained, or studied with the Codex Arcana, shows its name; any other shows "Unknown" with a flat
/// dark silhouette instead of its texture; creative mode always shows everything, and a block
/// with no item at all (pebbles, piles, snow layers, kiln parts) is always known, and so is one its structure locks
/// (<see cref="BlockType.SiteLocked"/>): nobody could take it to learn its name, and a puzzle's
/// pieces have to be told apart. The name is flagged red when the held item cannot mine the block, so a tool gate is
/// visible before the player tries it.
/// </summary>
public static class LookLabel
{
    /// <summary>What the label shows for a targeted block: its text, whether the block is known
    /// (an unknown one draws as a silhouette) and whether the held item can mine it.</summary>
    public readonly record struct State(string Text, bool Known, bool Mineable);

    /// <summary>
    /// The label for a targeted cell's block: an empty text with no target (air or an unknown id).
    /// <paramref name="knows"/> is what the player knows (<see cref="Recognizes"/>). The name is the one of the cell's own
    /// <paramref name="state"/> (<see cref="BlockType.DisplayNameFor"/>), so whoever sees the cell reads what became of it.
    /// </summary>
    public static State For(ushort blockId, bool creative, Func<ushort, bool> knows, Item? held,
        byte state = Mining.FullCubeState)
    {
        if (BlockType.ById[blockId] is not { } block) return new State("", false, false);
        var known = creative || !block.HasItem || block.SiteLocked || knows(blockId);
        // An unbreakable block reads red even in creative, where nothing else is gated
        var mineable = !block.Unbreakable && (creative || Mining.CanMine(blockId, held, state));
        return new State(known ? block.DisplayNameFor(state) : "Unknown", known, mineable);
    }

    /// <summary>Whether the owner of <paramref name="inventory"/> knows a block by sight: its item was obtained, the block
    /// mined, or it was studied with the Codex Arcana.</summary>
    public static bool Recognizes(Inventory inventory, ushort blockId) =>
        inventory.Knows(blockId) || (ArcanaThings.Of(blockId) is { } thing && inventory.Arcana.Scanned.Contains(thing));
}
