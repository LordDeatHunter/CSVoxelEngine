using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Config;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction.Stations;

/// <summary>
/// The right-clicks on a barrel, which only put things in or move its liquid: a full bucket pours, an empty one scoops, and
/// what it soaks or keeps dry goes in one a click (as many as fit while crouched). Taking the items out is the crouched
/// empty hand's (<see cref="StationTakeOut"/>). Water moves by the whole bucket, everything else by the ml. A refused click is
/// claimed all the same and says why, so a bucket is not emptied beside the barrel. Owned by <see cref="BlockInteractions"/>;
/// singleplayer, a client's prediction and the server's replay run it alike.
/// </summary>
internal sealed class BarrelInteraction(World world, ChunkManager chunks)
{
    /// <summary>One right-click on whatever is aimed at. Returns whether the click belonged to a barrel.</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id]?.Barrel is not { } profile) return false;

        var cell = new Vector3(x, y, z);
        var state = world.Stations.Smithing.Barrels.Ensure(cell, id);
        if (player.Inventory.HeldItem is not { } held)
        {
            // Only the crouched hand asks for the items, and gets here when they cannot be had
            if (!player.IsSneaking || state.Contents.Progress <= 0f || BarrelRules.Running(state.Contents) is not { } running) return false;
            Hint(player, $"{running.Working}: wait until it is done");
            return true;
        }
        if (held.UseAction == ItemUseAction.PlaceFluid && ContentRegistry.IsBarrelLiquid(BarrelLiquid.Fluid(held.UseFluidId)))
            PourBucket(state, profile, held, player, cell);
        else if (held.UseAction == ItemUseAction.PickupFluid || LiquidVessels.HoldsByMl(held)) return TryVessel(state, profile, held, player, cell);
        else if (profile.StoreOf(held.Id) != null || ContentRegistry.BarrelRecipeForInput(held.Id) != null) Put(state, profile, held, player, cell);
        else return false;
        return true;
    }

    // A bucket of a world fluid goes in whole or not at all
    private void PourBucket(BarrelManager.BarrelState state, BarrelProfile profile, Item bucket, PlayerContext player, Vector3 cell)
    {
        var fluid = BarrelLiquid.Fluid(bucket.UseFluidId);
        if (BarrelRules.WhyNotPour(state.Contents, profile, fluid, BarrelConfig.SourceMl) is { } why)
        {
            Hint(player, why);
            return;
        }
        if (!player.IsCreative && !player.Inventory.MorphTool(player.Inventory.SelectedToolInstance, bucket.UseResultId)) return;
        state.Contents = state.Contents.WithLiquid(fluid, BarrelConfig.SourceMl);
        Moved(player, cell);
    }

    // A vessel that carries by the ml pours what it holds, and scoops when it is empty or the barrel has no room for it.
    // False for one holding what no barrel does (molten metal)
    private bool TryVessel(BarrelManager.BarrelState state, BarrelProfile profile, Item vessel, PlayerContext player, Vector3 cell)
    {
        var inventory = player.Inventory;
        if (inventory.GetToolStack(inventory.SelectedToolInstance) is not { } stack) return false;
        string? why = null;
        if (stack.Get<CrucibleComponent>() is { IsEmpty: false } carried)
        {
            var material = carried.MostMoltenMaterial;
            var liquid = BarrelLiquid.Material(material);
            if (material == 0 || !ContentRegistry.IsBarrelLiquid(liquid)) return false;
            why = BarrelRules.WhyNotPour(state.Contents, profile, liquid, 1);
            if (why == null)
            {
                var ml = System.Math.Min(carried.MoltenOf(material), BarrelRules.RoomMl(state.Contents, profile));
                state.Contents = state.Contents.WithLiquid(liquid, ml);
                if (!player.IsCreative)
                {
                    stack.Set(carried.With(material, -ml, 0));
                    LiquidVessels.SettleEmpty(inventory, stack);
                }
                Moved(player, cell);
                return true;
            }
        }
        if (TryScoop(state, vessel, stack, inventory, out var none)) Moved(player, cell);
        else Hint(player, why ?? none);
        return true;
    }

    // What a recipe made comes out first, by the ml; a world fluid only as a whole bucket
    private static bool TryScoop(BarrelManager.BarrelState state, Item vessel, ItemStack stack, Inventory inventory, out string why)
    {
        why = "There is nothing to scoop out";
        foreach (var (liquid, ml) in state.Contents.Liquids)
        {
            var free = BarrelRules.DrainableMl(state.Contents, liquid);
            if (liquid.MaterialId != 0)
            {
                if (free == 0)
                {
                    why = $"{BarrelRules.Running(state.Contents)?.Working} needs the {liquid.DisplayName}";
                    continue;
                }
                var taken = LiquidVessels.Fill(inventory, stack.InstanceId, liquid.MaterialId, free);
                if (taken == 0)
                {
                    why = LiquidVessels.Judge(vessel, stack, liquid.MaterialId, out _, out _) == VesselVerdict.Full
                        ? "The bucket is full"
                        : $"That does not carry {liquid.DisplayName}";
                    continue;
                }
                state.Contents = state.Contents.WithLiquid(liquid, -taken);
                return true;
            }
            if (free < BarrelConfig.SourceMl)
            {
                why = free < ml
                    ? $"{BarrelRules.Running(state.Contents)?.Working} needs the {liquid.DisplayName}"
                    : $"Only {ml} ml {liquid.DisplayName}, a bucket takes {BarrelConfig.SourceMl}";
                continue;
            }
            if (vessel.UseAction != ItemUseAction.PickupFluid || vessel.UseFluidId != liquid.FluidId
                || !inventory.MorphTool(stack.InstanceId, vessel.UseResultId))
                continue;
            state.Contents = state.Contents.WithLiquid(liquid, -BarrelConfig.SourceMl);
            return true;
        }
        return false;
    }

    private void Put(BarrelManager.BarrelState state, BarrelProfile profile, Item held, PlayerContext player, Vector3 cell)
    {
        var inventory = player.Inventory;
        var most = player.IsSneaking ? int.MaxValue : 1;
        var put = 0;
        string? why = null;
        while (put < most && inventory.HeldItem?.Id == held.Id
               && (why = BarrelRules.WhyNotInsert(state.Contents, profile, held.Id)) == null)
        {
            state.Contents = BarrelRules.Insert(state.Contents, held.Id);
            put++;
            if (!player.IsCreative) BlockInteractions.SpendStationInput(inventory);
        }
        if (put > 0) world.Sounds.PlayAt(held.InsertSfx, cell + new Vector3(0.5f), player.PlayerId);
        else if (why != null) Hint(player, why);
    }

    // One press moves liquid once: a held button would scoop straight back what it poured
    private void Moved(PlayerContext player, Vector3 cell)
    {
        world.Interactions.VesselMoved = true;
        world.Sounds.PlayAt(SfxLibrary.PourGroup, cell + new Vector3(0.5f), player.PlayerId);
    }

    // Only the player's own screen hears of it: a server replaying the click has no one to tell
    private void Hint(PlayerContext player, string text)
    {
        if (player.Camera != null) world.Hud.Toast.Show(text);
    }
}
