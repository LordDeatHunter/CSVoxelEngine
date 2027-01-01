using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.Railway.Net;

/// <summary>
/// The server's side of the railway's wire: each pump the graph's journal (spans laid or broken, switches turned) goes to
/// every client; the spans of a chunk column go to the client that asks for the column, so a joining or travelling client
/// gets the track where it loads; and at the entity pace each client gets the carts within its reach
/// (<see cref="RailNetCodec"/>). Main thread only.
/// </summary>
internal sealed class RailSessions(ServerState state)
{
    // How far from a player its client hears of carts, in blocks
    private const float CartViewBlocks = 192f;

    private readonly List<CartSnapshot> _carts = [];

    private RailwaySystem Railway => state.World.Railway;

    /// <summary>Sends the changes the track went through since the last pump to every client.</summary>
    public void Pump()
    {
        var graph = Railway.Graph;
        var journal = graph.Journal;
        if (journal.Count == 0) return;
        if (state.Clients.Count == 0)
        {
            journal.Clear();
            return;
        }
        // A span laid and broken again within one pump goes out as its removal alone
        var count = 0;
        foreach (var change in journal)
            if (change.Kind != TrackChangeKind.Added || graph.Span(change.Id) != null)
                count++;
        count = System.Math.Min(count, RailNetCodec.MaxEntries);
        using var writer = new PacketWriter(NetMessage.RailTrack);
        writer.Write(count);
        var written = 0;
        foreach (var change in journal)
            if (written < count && RailNetCodec.WriteChange(writer, graph, change))
                written++;
        journal.Clear();
        if (count == 0) return;
        state.Broadcast(writer.ToArray());
    }

    /// <summary>Sends <paramref name="client"/> the spans that run through chunk column (cx, cz).</summary>
    public void SendColumn(ClientConnection client, int cx, int cz)
    {
        var graph = Railway.Graph;
        var spans = graph.SpansInColumn(cx, cz);
        if (spans.Count == 0) return;
        using var writer = new PacketWriter(NetMessage.RailTrack);
        writer.Write(spans.Count);
        foreach (var id in spans) RailNetCodec.WritePut(writer, graph, graph.Span(id)!);
        client.Send(writer.ToArray());
    }

    /// <summary>Sends each client the carts within its reach.</summary>
    public void BroadcastCarts()
    {
        var carts = Railway.Carts.Carts;
        foreach (var (id, client) in state.Clients)
        {
            if (!state.Players.TryGetValue(id, out var player)) continue;
            _carts.Clear();
            foreach (var cart in carts)
                if (Vector3.DistanceSquared(cart.Position, player.Position) <= CartViewBlocks * CartViewBlocks)
                    _carts.Add(CartSnapshot.Of(cart));
            using var writer = new PacketWriter(NetMessage.RailCarts);
            RailNetCodec.WriteCarts(writer, _carts);
            client.Send(writer.ToArray());
        }
    }
}
