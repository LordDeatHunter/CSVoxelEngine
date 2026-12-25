using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Simulation.Garden;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The server's side of the Lost Gardens' shows: what a garden's gates, vines and keys do goes to every player near it the
/// moment it happens (<see cref="NetMessage.GardenShow"/>), ahead of the cells it comes to, and a scene's start and end to
/// the player who watches it alone (<see cref="NetMessage.GardenScene"/>). The rules are all the world's
/// (<see cref="GardenManager"/>). Main thread only.
/// </summary>
internal sealed class GardenSessions
{
    private readonly ServerState _state;

    internal GardenSessions(ServerState state)
    {
        _state = state;
        var gardens = state.World.Gardens;
        gardens.Shown += Tell;
        if (gardens.Scenes is { } scenes) scenes.Watching += OnWatching;
    }

    private void Tell(GardenShow show)
    {
        if (_state.World.Gardens.Find(show.Garden) is not { } record) return;
        var middle = new Vector2(record.Site.CenterX, record.Site.CenterZ);
        using var writer = new PacketWriter(NetMessage.GardenShow);
        GardenNetCodec.WriteShow(writer, show);
        var frame = writer.ToArray();
        foreach (var (id, client) in _state.Clients)
            if (_state.Players.TryGetValue(id, out var player)
                && Vector2.Distance(new Vector2(player.Position.X, player.Position.Z), middle) <= GardenPlayConfig.ShowRadiusBlocks)
                client.Send(frame);
    }

    // A player who left the server has no client to tell
    private void OnWatching(IMobTarget target, GardenRecord record, int floor, bool playing)
    {
        if (target is not ServerPlayer player || !_state.Clients.TryGetValue(player.Id, out var client)) return;
        using var writer = new PacketWriter(NetMessage.GardenScene);
        GardenNetCodec.WriteScene(writer, record.Key, floor, playing);
        client.Send(writer.ToArray());
    }
}
