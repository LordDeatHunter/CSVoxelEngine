using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// Quenching (PR-6): a right-click on water with a hot forged part in hand (an item with a
/// <c>recipes/quench</c> recipe) turns one of it into the finished part, counted as a craft for quests. Flour is
/// wetted into dough the same way, with its recipe's own sound. Owned by <see cref="BlockInteractions"/>; main
/// thread only. A client claims the click and leaves the change to its server.
/// </summary>
internal sealed class QuenchInteraction(World world, ChunkManager chunks)
{
    private ushort _water;

    /// <summary>Claims a right-click on a water cell with a quenchable item in hand and quenches one of it: the input
    /// leaves the hand and its result goes to the inventory, or drops where it does not fit.</summary>
    internal bool TryQuench(float maxDistance, PlayerContext player)
    {
        var inventory = player.Inventory;
        if (inventory.HeldItem is not { } held || ContentRegistry.QuenchRecipeForInput(held.Id) is not { } recipe) return false;
        if (!player.Raycast(maxDistance, chunks, out var hit, out _, includeFluids: true)) return false;
        if (_water == 0) _water = ContentRegistry.RequireBlock("water").Id;
        if (!chunks.TryGetCell((int)hit.X, (int)hit.Y, (int)hit.Z, out var id, out _) || id != _water) return false;
        if (world.IsClientMode) return true;

        inventory.ConsumeSelected();
        world.Sounds.PlayAt(recipe.Sfx ?? SfxLibrary.QuenchGroup, hit + new Vector3(0.5f));
        // A quenched part is the end of its work, so it counts as a craft, like the forge's hot part before it
        player.Quests?.OnCrafted(recipe.ResultId, recipe.ResultCount);
        for (var i = 0; i < recipe.ResultCount; i++)
            if (!inventory.Add(recipe.ResultId))
                world.DropSpawner.Spawn(recipe.ResultId, hit);
        return true;
    }
}
