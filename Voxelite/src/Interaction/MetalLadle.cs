using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation;

namespace VoxelEngine.Interaction;

/// <summary>
/// Fills the vessel in hand with the molten metal standing in a kiln's crucible or a smeltery, by a right-click on the
/// furnace or on a faucet set against it: as much of the metal the furnace pours (<see cref="KilnManager.PourMaterial"/>)
/// as the vessel has room for, by the rules every vessel follows (<see cref="LiquidVessels.Judge"/>). A client claims the
/// click and leaves the metal to its server.
/// </summary>
internal sealed class MetalLadle(World world, KilnManager kilns)
{
    internal const string NoFire = "A bucket cannot stand in a fire: melt the metal in a crucible first";

    /// <summary>Fills the vessel in <paramref name="player"/>'s hand at the furnace itself. A vessel with a handle always
    /// claims the click, saying why it took nothing, since it never goes into the fire; a crucible that takes nothing leaves
    /// it to the hearth.</summary>
    internal bool TryAtFurnace(Vector3 anchor, PlayerContext player)
    {
        if (TryFill(anchor, player, out var verdict)) return true;
        var held = player.Inventory.HeldItem;
        if (held is not ({ CrucibleHandle: true } or { LiquidForms.Count: > 0 })) return false;
        // Only the player's own screen hears of it
        if (player.Camera != null)
            world.Hud.Toast.Show(verdict switch
            {
                VesselVerdict.Full => "The bucket is full",
                VesselVerdict.HoldsOther => "The bucket holds something else",
                _ => NoFire,
            });
        return true;
    }

    /// <summary>Fills the vessel in hand from the smeltery at <paramref name="anchor"/> when it takes the metal running
    /// there; anything else leaves the click to the faucet.</summary>
    internal bool TryAtFaucet(Vector3 anchor, PlayerContext player) => TryFill(anchor, player, out _);

    private bool TryFill(Vector3 anchor, PlayerContext player, out VesselVerdict verdict)
    {
        verdict = VesselVerdict.NoContainer;
        var inventory = player.Inventory;
        var instance = inventory.SelectedToolInstance;
        if (instance == 0 || !LiquidVessels.HoldsByMl(inventory.HeldItem) || inventory.GetToolStack(instance) is not { } vessel
            || kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is not { } furnace)
            return false;
        var metal = KilnManager.PourMaterial(furnace);
        verdict = LiquidVessels.Judge(vessel.Item, vessel, metal, out var room, out _);
        if (verdict != VesselVerdict.Takes) return false;
        // The press fills once: a held button would go on to the faucet's own click
        world.Interactions.VesselMoved = true;
        if (world.IsClientMode) return true;
        LiquidVessels.Fill(inventory, instance, metal, kilns.Drain(anchor, metal, room));
        world.Sounds.PlayAt(SfxLibrary.PourGroup, anchor + new Vector3(0.5f), player.PlayerId);
        return true;
    }
}
