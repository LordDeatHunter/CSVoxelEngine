using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Waystones;

/// <summary>
/// Waystone scrolls: writing one (<see cref="TryBind"/>, a right-click with paper or an empty scroll in hand on a
/// waystone the player has discovered) and reading one (<see cref="TryRead"/>, which discovers the waystone it leads to
/// for the reader). A client runs both as its prediction, judged on its own discovered list; the server's replay decides
/// and its inventory snapshot brings the outcome. Main thread only.
/// </summary>
internal sealed class WaystoneScrolls(World world)
{
    /// <summary>
    /// Binds the paper or empty scroll <paramref name="player"/> holds to the waystone at <paramref name="cell"/>: one
    /// paper becomes a scroll (creative keeps the paper). False, changing nothing, for anything else in hand, a waystone
    /// the player has not discovered (or one standing where a lost one did) or no room for the scroll.
    /// </summary>
    internal bool TryBind(PlayerContext player, Vector3 cell)
    {
        var inventory = player.Inventory;
        if (inventory.HeldItem is not { BindsToId: not 0 } held) return false;
        var (x, y, z) = cell.BlockCell();
        if (!inventory.Waystones.TryGetName(x, y, z, out var name)) return false;
        if (!world.IsClientMode)
        {
            if (world.Waystones.Registry.Peek(x, y, z) is not { Lost: false } record) return false;
            name = record.Name;
        }
        if (!Write(inventory, held.BindsToId, new WaystoneScrollComponent(x, y, z, name), player.IsCreative)) return false;
        world.Sounds.PlayAt(BlockSounds.InsertSoftGroup, player.Eye, player.PlayerId);
        return true;
    }

    /// <summary>
    /// <paramref name="player"/> reads a scroll bound to <paramref name="target"/>: the waystone joins their discovered
    /// list under its current name. False, changing nothing, when they know it already or it was lost.
    /// </summary>
    internal bool TryRead(PlayerContext player, in WaystoneScrollComponent target)
    {
        var known = player.Inventory.Waystones;
        if (known.Contains(target.X, target.Y, target.Z)) return false;
        if (world.IsClientMode) return true;
        if (world.Waystones.Registry.Peek(target.X, target.Y, target.Z) is not { Lost: false } record)
        {
            world.Accounts.ToastFor(player.Inventory, $"The waystone {target.Name} is lost");
            return false;
        }
        known.Add(target.X, target.Y, target.Z, record.Name);
        world.Accounts.FlagInventoryChanged(player);
        world.Sounds.PlayAt(SfxLibrary.WaystoneDiscoverGroup, player.Eye);
        world.Accounts.ToastFor(player.Inventory, $"Discovered {record.Name}");
        return true;
    }

    // An empty scroll in hand is written on where it is; paper is spent for a new scroll, in the hand when it is free
    private static bool Write(Inventory inventory, ushort scrollId, in WaystoneScrollComponent target, bool creative)
    {
        if (inventory.GetToolStack(inventory.SelectedToolInstance) is { } empty)
        {
            if (empty.Has<WaystoneScrollComponent>()) return false;
            target.WriteOn(empty);
            return true;
        }
        if (!inventory.CanAccept(scrollId)) return false;
        if (!creative) inventory.ConsumeSelected();
        var scroll = new ItemStack(0, scrollId);
        target.WriteOn(scroll);
        return inventory.AddLifted(scroll);
    }
}
