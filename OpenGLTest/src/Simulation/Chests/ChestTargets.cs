using System.Numerics;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// The rules of reaching a <see cref="ChestTarget"/> as a player, shared by singleplayer and a server: a chest block by
/// <see cref="ChestAccess"/> (one that is barred stays shut), a cart's chest by the railway
/// (<c>RailwaySystem.CartChest</c>: a chest cart in reach, its chunk loaded, standing or rolling slowly to be opened), a mount's
/// by <see cref="MountChests"/>.
/// Main thread only.
/// </summary>
public static class ChestTargets
{
    /// <summary>
    /// Opens a target for a player at <paramref name="eye"/>: its contents, or null when it cannot be opened. A locked
    /// chest block's first opening takes a key from <paramref name="opener"/>.
    /// </summary>
    public static ChestState? TryOpen(World world, ChestTarget target, Vector3 eye, Inventory? opener)
    {
        if (target.IsCart) return world.Railway.CartChest(target.CartId, eye, World.InteractionReach, opening: true);
        if (target.IsMount) return MountChests.Reach(world, target.MountId, eye);
        return ChestAccess.TryOpen(world.Stations.Chests, world.GetChunkManager(), eye, target.X, target.Y, target.Z,
            World.InteractionReach, opener);
    }

    /// <summary>Whether <paramref name="player"/> is allowed at the target at all: a mount's chests are its owner's and their
    /// group's; anything else is anybody's.</summary>
    internal static bool Allows(World world, ChestTarget target, PlayerContext player) =>
        !target.IsMount || MountChests.Find(world.Populations.Wildlife, target.MountId) is not { Bond: { } bond }
        || world.RightClick.Taming.MayHandle(bond, player);

    /// <summary>Answers the local player's hand on a chest that stays shut: it rattles, and a toast says
    /// <paramref name="why"/>.</summary>
    internal static void Refuse(World world, (int X, int Y, int Z) cell, string why)
    {
        world.Hud.Toast.Show(why);
        world.Openables.ChestLids.Wobble(cell.X, cell.Y, cell.Z);
    }

    /// <summary>The contents of a target a player already has open, or null once it is gone, out of reach or unloaded
    /// (a moving cart stays open).</summary>
    public static ChestState? StillOpen(World world, ChestTarget target, Vector3 eye)
    {
        if (target.IsCart) return world.Railway.CartChest(target.CartId, eye, World.InteractionReach, opening: false);
        if (target.IsMount) return MountChests.Reach(world, target.MountId, eye);
        var chunks = world.GetChunkManager();
        if (!ChestManager.TryProfileAt(chunks, target.X, target.Y, target.Z, out _)) return null;
        if (!ChestAccess.InReach(eye, target.X, target.Y, target.Z, World.InteractionReach)) return null;
        return world.Stations.Chests.Peek(target.X, target.Y, target.Z);
    }
}
