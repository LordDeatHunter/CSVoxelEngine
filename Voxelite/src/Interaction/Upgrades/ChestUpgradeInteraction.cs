using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction.Upgrades;

/// <summary>
/// The right-click of a chest upgrade kit (<see cref="ItemUseAction.UpgradeChest"/>) on a chest: one of the kit's own
/// chests becomes the next one where it stands, facing the same way and keeping everything in its slot, with the new
/// chest's extra slots empty behind it. Any other chest refuses the kit and says which it needs, so no tier is skipped.
/// The authoritative world changes the block and spends the kit; a client claims the click and leaves both to its server.
/// Owned by <see cref="BlockInteractions"/>; main thread only.
/// </summary>
internal sealed class ChestUpgradeInteraction(World world, ChunkManager chunks, BlockInteractions interactions)
{
    /// <summary>Uses the kit in <paramref name="player"/>'s hand on the chest aimed at. False when there is no kit or no
    /// chest, or the chest is barred, which rattles for a kit as for a hand.</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        if (player.Inventory.HeldItem is not { UseAction: ItemUseAction.UpgradeChest } kit) return false;
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out var state) || BlockType.ById[id]?.Chest == null
            || chunks.IsChestBarred(x, y, z)) return false;

        if (!kit.UpgradesFrom.Contains(id))
        {
            // Only the player's own screen hears of it: a server replaying the click has no one to tell
            if (player.Camera != null)
                world.Hud.Toast.Show($"This kit upgrades a {string.Join(" or a ", kit.UpgradesFrom.Select(from => BlockType.ById[from]!.DisplayName))}");
            return true;
        }
        if (world.IsClientMode) return true;

        var cell = new Vector3(x, y, z);
        if (!interactions.ReplaceCell(cell, kit.UseBlockId, state)) return true;
        // One that was never used holds no state yet and starts with its new slots; whoever looks into it sees them at once
        world.Stations.Chests.Peek(x, y, z)?.Grow(BlockType.ById[kit.UseBlockId]!.Chest!.Slots);
        if (!player.IsCreative) BlockInteractions.SpendStationInput(player.Inventory);
        world.Sounds.PlayAt(SfxLibrary.MultiblockFormGroup, cell + new Vector3(0.5f));
        return true;
    }
}
