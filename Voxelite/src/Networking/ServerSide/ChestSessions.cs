using System.Collections.Generic;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's side of chests: which chest each player has open, the three requests that work it, and the stacking into
/// the chests around a player. A chest is
/// shared and the server's alone: any number of players may have the same one open, every move is judged here
/// (<see cref="ChestAccess"/>) against the mover's own inventory, and the new contents go to everyone who has that chest
/// open (<see cref="NetMessage.ChestContents"/>), the mover's inventory following through the usual changed-inventory
/// snapshot. A chest that is out of reach, broken or blasted away closes for its viewers. A chest cart's chest is worked the
/// same way (<see cref="ChestTarget"/>, <see cref="ChestTargets"/>) and closes when its cart leaves reach, breaks or its
/// chunk unloads; so are the chests of a tamed mount, for its owner and their group. Main thread only.
/// </summary>
internal sealed class ChestSessions(ServerState state)
{
    // Scratch for the per-pump sweep, so a quiet frame allocates nothing
    private readonly List<ServerPlayer> _closing = [];
    // The chests at least one player has open, rebuilt each pump (the cells among them for the world's lids)
    private readonly HashSet<ChestTarget> _viewed = [];
    private readonly HashSet<(int X, int Y, int Z)> _viewedCells = [];
    // The contents version each viewed chest was last sent at, so a change nobody's move made still reaches its viewers
    private readonly Dictionary<ChestTarget, int> _sentVersions = [];
    private readonly List<ChestTarget> _unviewed = [];

    /// <summary>A player asks to open a chest (a block, a cart's or a mount's): its contents come back, or the closed answer when
    /// it cannot be opened (not a chest, unloaded, out of reach, a cart rolling too fast, dead player).</summary>
    internal void OnOpen(ClientConnection client, PacketReader reader)
    {
        var target = ChestNetCodec.ReadOpen(reader);
        if (!state.Players.TryGetValue(client.Id, out var player)) return;
        player.OpenChest = null;
        if (player.IsDead || !ChestTargets.Allows(state.World, target, player.Context))
        {
            SendClosed(client);
            return;
        }

        var locked = target.IsBlock
            && ChestAccess.IsLocked(state.World.Stations.Chests, state.World.GetChunkManager(), target.X, target.Y, target.Z, out _);
        var chest = ChestTargets.TryOpen(state.World, target, player.Position, player.Inventory);
        if (chest == null)
        {
            SendClosed(client);
            return;
        }
        // A locked chest's first opening took a key
        if (locked) player.InventoryChanged = true;
        player.OpenChest = target;
        if (target.IsBlock) state.World.Landmarks.OnChestOpened(target.Cell);
        SendContents(client, target, chest);
        _sentVersions[target] = chest.Version;
    }

    /// <summary>A player moves things between its inventory and the chest it has open.</summary>
    internal void OnMove(ClientConnection client, PacketReader reader)
    {
        var move = ChestNetCodec.ReadMove(reader);
        if (!state.Players.TryGetValue(client.Id, out var player) || player.OpenChest is not { } target) return;
        var chest = ChestTargets.StillOpen(state.World, target, player.Position);
        if (chest == null)
        {
            Close(player);
            return;
        }

        var moved = ChestAccess.Apply(player.Inventory, chest, move, player.Creative);
        if (moved > 0) player.InventoryChanged = true;
        // Everyone looking at this chest sees the change, the mover included (a refused move re-sends the truth)
        BroadcastContents(target, chest);
    }

    /// <summary>A player stacks what it holds into the chests around it; whoever looks into one of them sees it with the
    /// next <see cref="Tick"/>.</summary>
    internal void OnStackNearby(ClientConnection client)
    {
        if (!state.Players.TryGetValue(client.Id, out var player) || player.IsDead) return;
        if (NearbyChests.Stack(state.World, player.Position, player.Inventory) > 0) player.InventoryChanged = true;
    }

    /// <summary>A player closed its chest panel.</summary>
    internal void OnClose(ClientConnection client)
    {
        if (state.Players.TryGetValue(client.Id, out var player))
            player.OpenChest = null;
    }

    /// <summary>
    /// Once a pump: closes the chest of every player who walked out of reach, died, or whose chest no longer exists
    /// (broken, blasted, replaced), telling them with the closed answer. Then tells the world's lids which chests
    /// still have a viewer (<see cref="ChestLids.SetViewed"/>), which the station broadcast carries to every client:
    /// a chest's lid opens for everyone when its first viewer arrives and shuts when its last one leaves. Last, a viewed
    /// chest whose contents changed since they were last sent (by anything but a viewer's move, which sends at once) goes
    /// to its viewers again, so every open panel shows the truth.
    /// </summary>
    internal void Tick()
    {
        _closing.Clear();
        foreach (var player in state.PlayerList)
            if (player.OpenChest is { } target && (player.IsDead || ChestTargets.StillOpen(state.World, target, player.Position) == null))
                _closing.Add(player);
        foreach (var player in _closing)
            Close(player);

        _viewed.Clear();
        _viewedCells.Clear();
        foreach (var player in state.PlayerList)
            if (player.OpenChest is { } target)
            {
                _viewed.Add(target);
                if (target.IsBlock) _viewedCells.Add(target.Cell);
            }
        state.World.Openables.ChestLids.SetViewed(_viewedCells);

        foreach (var target in _viewed)
        {
            if (Peek(target) is not { } chest) continue;
            if (_sentVersions.TryGetValue(target, out var sent) && sent == chest.Version) continue;
            BroadcastContents(target, chest);
        }
        _unviewed.Clear();
        foreach (var target in _sentVersions.Keys)
            if (!_viewed.Contains(target)) _unviewed.Add(target);
        foreach (var target in _unviewed)
            _sentVersions.Remove(target);
    }

    // A viewed chest's contents as they stand, wherever its viewer is
    private ChestState? Peek(ChestTarget target) => target.IsCart
        ? state.World.Railway.Carts.Find(target.CartId)?.Chest
        : target.IsMount ? MountChests.Find(state.World.Populations.Wildlife, target.MountId)?.Bond?.Chests
        : state.World.Stations.Chests.Peek(target.X, target.Y, target.Z);

    private void Close(ServerPlayer player)
    {
        player.OpenChest = null;
        if (state.Clients.TryGetValue(player.Id, out var client))
            SendClosed(client);
    }

    private void BroadcastContents(ChestTarget target, ChestState chest)
    {
        _sentVersions[target] = chest.Version;
        foreach (var player in state.PlayerList)
            if (player.OpenChest == target && state.Clients.TryGetValue(player.Id, out var client))
                SendContents(client, target, chest);
    }

    private static void SendContents(ClientConnection client, ChestTarget target, ChestState chest)
    {
        using var writer = new PacketWriter(NetMessage.ChestContents);
        ChestNetCodec.WriteOpenContents(writer, target, chest);
        client.Send(writer.ToArray());
    }

    private static void SendClosed(ClientConnection client)
    {
        using var writer = new PacketWriter(NetMessage.ChestContents);
        ChestNetCodec.WriteClosed(writer);
        client.Send(writer.ToArray());
    }
}
