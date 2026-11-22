using System.Linq;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic;

/// <summary>
/// The one rule of studying an item in the codex, GL-free and shared by singleplayer, a client's prediction
/// and the server's <see cref="Networking.ServerSide.InventoryIntentRules"/>: with a codex in the inventory,
/// an item that carries an aspect and was not studied before is spent (as many as its aspects ask, the most
/// of them; nothing in creative) and recorded, and every stage its aspects reach by it teaches its spell
/// parts through <see cref="KnownSpellParts.Learn"/>. One study counts for every aspect the item carries.
/// </summary>
internal static class CodexStudy
{
    /// <summary>Whether <paramref name="inventory"/> holds a codex (an item whose use opens it).</summary>
    public static bool HasCodex(Inventory inventory)
    {
        foreach (var item in ItemRegistry.All)
            if (item.UseAction == ItemUseAction.OpenCodex && inventory.CountFor(item.Id) > 0) return true;
        return false;
    }

    /// <summary>How many of <paramref name="item"/> one study spends: the most any of its aspects asks; 0 when it carries none.</summary>
    public static int CountNeeded(ushort item)
    {
        var needed = 0;
        foreach (var aspect in AspectRegistry.ForItem(item))
            needed = System.Math.Max(needed, aspect.CountOf(item));
        return needed;
    }

    /// <summary>What a study of <paramref name="item"/> would come to; changes nothing.</summary>
    public static CodexVerdict Judge(Inventory inventory, ushort item, bool creative)
    {
        if (!HasCodex(inventory)) return CodexVerdict.NoCodex;
        var needed = CountNeeded(item);
        if (needed == 0) return CodexVerdict.NoAspect;
        if (inventory.StudiedItems.Contains(item)) return CodexVerdict.AlreadyStudied;
        return creative || inventory.CountFor(item) >= needed ? CodexVerdict.Study : CodexVerdict.NotEnough;
    }

    /// <summary>
    /// Studies <paramref name="item"/> when <see cref="Judge"/> allows it and returns whether it did; a refusal
    /// changes nothing. A client passes null <paramref name="mana"/>: it only predicts the inventory, its
    /// pool is mirrored from the server's status.
    /// </summary>
    public static bool TryStudy(Inventory inventory, ushort item, bool creative, PlayerMana? mana)
    {
        if (Judge(inventory, item, creative) != CodexVerdict.Study) return false;
        if (!creative) inventory.Remove(item, CountNeeded(item));
        inventory.MarkStudied(item);

        foreach (var aspect in AspectRegistry.ForItem(item))
        {
            var studies = aspect.Studies(inventory.StudiedItems);
            foreach (var stage in aspect.Stages)
            {
                if (stage.Studies > studies) break;
                KnownSpellParts.Learn(inventory, stage.Teaches.Select(part => part.Key), mana);
            }
        }
        return true;
    }
}
