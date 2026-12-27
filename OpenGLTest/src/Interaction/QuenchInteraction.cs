using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Player;

namespace VoxelEngine.Interaction;

/// <summary>
/// Wetting: a right-click on water with an item in hand that has a <c>recipes/quench</c> recipe (flour) turns one of it into
/// the result (dough), counted as a craft for quests. Hot metal is thrown in instead (<see cref="Simulation.HotMetalQuench"/>). Owned by <see cref="BlockInteractions"/>; main
/// thread only. A client claims the click and leaves the change to its server.
/// </summary>
internal sealed class QuenchInteraction(World world, ChunkManager chunks)
{
    private ushort _water;

    /// <summary>Claims a right-click on a water cell with a item in hand that water changes and wets one of it: the input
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
        player.Quests?.OnCrafted(recipe.ResultId, recipe.ResultCount);
        world.DropSpawner.Spawn(recipe.ResultId, hit, recipe.ResultCount - inventory.AddUpTo(recipe.ResultId, recipe.ResultCount));
        return true;
    }
}
