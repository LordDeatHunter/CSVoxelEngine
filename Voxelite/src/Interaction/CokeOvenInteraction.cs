using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// The right-clicks on a coke oven: an empty hand takes the products (or the raw load of an unlit oven), an empty bucket
/// draws the creosote, fuel goes into the firebox and a dry-burn input into the chamber. What is both (coal) goes where the
/// player points: the bottom layer is the firebox, everything above it the chamber. Owned by
/// <see cref="BlockInteractions"/>; singleplayer, a client's prediction and the server's replay run it alike.
/// </summary>
internal sealed class CokeOvenInteraction(World world, ChunkManager chunks,
    Action<Inventory, IReadOnlyList<ushort>, Vector3> giveAll)
{
    private CokeOvenManager Ovens => world.Stations.Smithing.CokeOvens;

    /// <summary>Resolves the oven a cell belongs to and makes sure it is tracked; false when it belongs to none.</summary>
    internal bool TryTrackAt(int x, int y, int z, out Vector3 anchor)
    {
        if (!Multiblock.TryResolveAnchor(chunks, x, y, z, out anchor, out var facing, out var type)
            || type is not { CokeOven: not null })
            return false;
        Ovens.Ensure(anchor, facing, type.Id);
        return true;
    }

    /// <summary>A crouched click on an oven with a block it chars (a log): <see cref="TryUse"/>, which any other crouched
    /// click with a block in hand never reaches, since that places the block.</summary>
    internal bool TryFillWithBlocks(float maxDistance, PlayerContext player) =>
        player.IsSneaking && player.Inventory.HeldItem is BlockItem held
        && ContentRegistry.DryBurnRecipeForInput(held.Id) != null && TryUse(maxDistance, player);

    /// <summary>One right-click on whatever is aimed at. Returns whether the click belonged to an oven; a fire starter
    /// falls through to its own use, which lights the oven.</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!TryTrackAt(x, y, z, out var anchor)) return false;

        var state = Ovens.StateAt(anchor)!;
        var inventory = player.Inventory;
        if (inventory.HeldItem is not { } held)
        {
            var output = new List<ushort>();
            if (Ovens.TryCollect(anchor, output) || Ovens.TryUnload(anchor, output)) giveAll(inventory, output, anchor);
            return true;
        }

        var cell = new Vector3(x, y, z);
        var burns = held.FuelSeconds > 0f;
        // As on a kiln: a starter that burns too feeds a cold, empty firebox, and any firebox while crouched
        if (held.UseAction == ItemUseAction.IgniteCampfire)
        {
            if (!burns || !(player.IsSneaking || state is { Lit: false, Fuel: 0 })) return false;
            Feed(state, anchor, held, player, cell);
            return true;
        }
        if (LiquidVessels.FilledWith(held, state.Profile.LiquidId) is { } filled)
        {
            Draw(state, anchor, filled, player, cell);
            return true;
        }

        var chars = ContentRegistry.DryBurnRecipeForInput(held.Id);
        if (burns && (chars == null || y == (int)anchor.Y))
        {
            Feed(state, anchor, held, player, cell);
            return true;
        }
        if (chars == null) return held is not BlockItem;
        if (!Put(player, held, player.IsSneaking ? int.MaxValue : chars.InputCount, () => Ovens.TryLoad(anchor, held.Id), cell))
            Hint(player, state.ResultCount > 0 ? $"Take the {Inventory.DisplayName(state.ResultId)} out first"
                : state.InputId != held.Id ? $"There is {Inventory.DisplayName(state.InputId)} in the chamber"
                : "The chamber is full");
        return true;
    }

    private void Feed(CokeOvenState state, Vector3 anchor, Item fuel, PlayerContext player, Vector3 cell)
    {
        if (!Put(player, fuel, player.IsSneaking ? int.MaxValue : 1, () => Ovens.TryAddFuel(anchor, fuel), cell))
            Hint(player, state.Fuel >= state.Profile.FuelCap
                ? "The firebox is full"
                : $"There is {Inventory.DisplayName(state.FuelItemId)} in the firebox");
    }

    // An empty bucket takes a whole bucket of liquid or none, since a bucket of it has no levels
    private void Draw(CokeOvenState state, Vector3 anchor, Item filled, PlayerContext player, Vector3 cell)
    {
        if (state.LiquidMl < filled.LiquidMl)
        {
            var name = ContentRegistry.MoltenMaterialById(filled.LiquidId)!.DisplayName;
            Hint(player, $"Only {state.LiquidMl} ml of {name}, a bucket takes {filled.LiquidMl}");
            return;
        }
        if (!player.Inventory.MorphTool(player.Inventory.SelectedToolInstance, filled.Id)) return;
        Ovens.Drain(anchor, filled.LiquidMl);
        world.Sounds.PlayAt(SfxLibrary.PourGroup, cell + new Vector3(0.5f), player.PlayerId);
    }

    // Puts up to `count` of the held item in, one unit at a time, until the oven or the hand has no more
    private bool Put(PlayerContext player, Item held, int count, Func<bool> insert, Vector3 cell)
    {
        var inventory = player.Inventory;
        var put = 0;
        while (put < count && inventory.HeldItem?.Id == held.Id && insert())
        {
            put++;
            if (!player.IsCreative) BlockInteractions.SpendStationInput(inventory);
        }
        if (put == 0) return false;
        world.Sounds.PlayAt(held.InsertSfx, cell + new Vector3(0.5f), player.PlayerId);
        return true;
    }

    // Only the player's own screen hears of it: a server replaying the click has no one to tell
    private void Hint(PlayerContext player, string text)
    {
        if (player.Camera != null) world.Hud.Toast.Show(text);
    }
}
