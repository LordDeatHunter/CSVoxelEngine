using System.Linq;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;

namespace VoxelEngine.Electricity.Net;

/// <summary>
/// The server's side of the wires: each pump the changes since the last go to every client, and the wires of a chunk
/// column go to the client that asks for the column, so a joining or traveling client gets them where it loads
/// (<see cref="WireNetCodec"/>). Main thread only.
/// </summary>
internal sealed class WireSessions(ServerState state)
{
    private WireGraph Graph => state.World.Electricity.Graph;

    /// <summary>Sends the wires hung and taken down since the last pump to every client.</summary>
    public void Pump()
    {
        var journal = Graph.Journal;
        if (journal.Count == 0) return;
        // One hung and taken down again within one pump goes out as gone alone
        var changes = journal.Where(c => !c.Hung || Graph.Span(c.Id) != null).ToList();
        journal.Clear();
        if (state.Clients.Count == 0) return;
        foreach (var part in changes.Chunk(WireNetCodec.MaxEntries))
        {
            using var writer = new PacketWriter(NetMessage.Wires);
            writer.Write(part.Length);
            foreach (var change in part)
                if (change.Hung) WireNetCodec.WriteHung(writer, Graph.Spans[change.Id]);
                else WireNetCodec.WriteGone(writer, change.Id);
            state.Broadcast(writer.ToArray());
        }
    }

    /// <summary>Sends <paramref name="client"/> the wires over chunk column (cx, cz).</summary>
    public void SendColumn(ClientConnection client, int cx, int cz)
    {
        var ids = Graph.InColumn(cx, cz);
        if (ids.Count == 0) return;
        using var writer = new PacketWriter(NetMessage.Wires);
        var sent = System.Math.Min(ids.Count, WireNetCodec.MaxEntries);
        writer.Write(sent);
        foreach (var id in ids.Take(sent)) WireNetCodec.WriteHung(writer, Graph.Spans[id]);
        client.Send(writer.ToArray());
    }
}
