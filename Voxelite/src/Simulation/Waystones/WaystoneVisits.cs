using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Waystones;

/// <summary>
/// The waystones and what players do at them: discover one, rename it, travel to another. Owned by <see cref="World"/>; main
/// thread only.
/// </summary>
internal sealed class WaystoneVisits
{
    private readonly World _world;
    private readonly ChunkManager _chunks;

    /// <summary>The waystone registry (names, first discoverers, lost flags); authoritative worlds only.</summary>
    public WaystoneManager Registry { get; } = new();

    /// <summary>The local player's waystone trip, held until its destination loads (see <see cref="WaystoneTravel"/>);
    /// on a client, the hold on the spot the server landed it on.</summary>
    internal WaystoneTravel Travel { get; }

    internal WaystoneVisits(World world, ChunkManager chunks)
    {
        _world = world;
        _chunks = chunks;
        Travel = new WaystoneTravel(world.Camera, world.LocalPlayer, chunks);
    }

    /// <summary>
    /// <paramref name="player"/> activates the waystone at <paramref name="cell"/> (see
    /// <see cref="WaystoneManager.DiscoverFor"/>); on a server a waystone new to that player flags its inventory
    /// snapshot for resending. Null on a client, for an unloaded cell or a cell holding no waystone.
    /// </summary>
    public WaystoneDiscovery? DiscoverWaystoneFor(PlayerContext player, Vector3 cell)
    {
        if (_world.IsClientMode) return null;
        var found = Registry.DiscoverFor(_chunks, player, (int)cell.X, (int)cell.Y, (int)cell.Z);
        if (found is not { NewToPlayer: true }) return found;
        _world.Accounts.FlagInventoryChanged(player);
        _world.Sounds.PlayAt(SfxLibrary.WaystoneDiscoverGroup, cell + new Vector3(0.5f, 1f, 0.5f));
        return found;
    }

    /// <summary><paramref name="player"/> renames the waystone at <paramref name="cell"/>, which only its first
    /// discoverer may (see <see cref="WaystoneManager.TryRenameFor"/>); on a server the renamer's snapshot is resent.</summary>
    public bool RenameWaystoneFor(PlayerContext player, Vector3 cell, string? name)
    {
        if (_world.IsClientMode || !Registry.TryRenameFor(player, (int)cell.X, (int)cell.Y, (int)cell.Z, name)) return false;
        _world.Accounts.FlagInventoryChanged(player);
        return true;
    }

    /// <summary>
    /// The local player, standing at the waystone at <paramref name="from"/>, travels to the one at <paramref name="to"/>
    /// (<see cref="WaystoneTeleport"/>: discovered, not lost, mana strictly over half unless creative or flying, which the
    /// trip drains). On <see cref="WaystoneTeleportVerdict.Teleport"/> the trip starts (<see cref="WaystoneTravel"/>); a
    /// refusal changes nothing. Singleplayer only: a client or a server refuses (<see cref="WaystoneTeleportVerdict.NotAtWaystone"/>),
    /// a server's players travel through their own intent.
    /// </summary>
    public WaystoneTeleportVerdict TeleportViaWaystone(Vector3 from, Vector3 to)
    {
        var fromCell = ((int)from.X, (int)from.Y, (int)from.Z);
        var toCell = ((int)to.X, (int)to.Y, (int)to.Z);
        if (_world.IsClientMode || _world.IsServerMode || !_world.IsPlaying
            || !WaystoneTeleport.IsAtWaystone(_chunks, _world.Camera.Position, fromCell, World.InteractionReach))
            return WaystoneTeleportVerdict.NotAtWaystone;
        var verdict = WaystoneTeleport.TryPay(_world.Inventory.Waystones, Registry.Peek(toCell.Item1, toCell.Item2, toCell.Item3),
            fromCell, toCell, WaystoneTeleport.IsFree(_world.Camera.IsCreative, _world.Camera.IsFlying), _world.LocalPlayer.Mana);
        if (verdict != WaystoneTeleportVerdict.Teleport) return verdict;
        _world.Sounds.Play(SfxLibrary.WaystoneTravelGroup);
        Travel.Begin(toCell);
        return verdict;
    }
}
