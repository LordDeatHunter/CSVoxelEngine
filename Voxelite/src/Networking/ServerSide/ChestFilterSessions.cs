using System.Collections.Generic;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>The magnifying glass's side of the server (<see cref="ChestFilter"/>): keeps each player's search term and, as
/// clients know no chest's contents, finds the matches around the player for it. Main thread only.</summary>
internal sealed class ChestFilterSessions(ServerState state)
{
    private double _untilSearch;

    /// <summary>A player searches for a new term, answered at once; an empty one ends the search.</summary>
    internal void OnTerm(ClientConnection client, PacketReader reader)
    {
        var term = ChestFilter.Clean(reader.ReadString());
        if (!state.Players.TryGetValue(client.Id, out var player)) return;
        player.ChestFilterTerm = term;
        player.ChestFilterSent = null;
        if (term.Length > 0) Send(player, client);
    }

    /// <summary>Once a pump: every <see cref="ChestConfig.FilterIntervalSeconds"/>, searches again for each player holding
    /// the glass, who hears of it when the matches changed.</summary>
    internal void Tick(double deltaTime)
    {
        _untilSearch -= deltaTime;
        if (_untilSearch > 0) return;
        _untilSearch = ChestConfig.FilterIntervalSeconds;
        foreach (var player in state.PlayerList)
            if (player.ChestFilterTerm.Length > 0 && ChestFilter.IsHeld(player.Inventory)
                                                  && state.Clients.TryGetValue(player.Id, out var client))
                Send(player, client);
    }

    private void Send(ServerPlayer player, ClientConnection client)
    {
        HashSet<(int X, int Y, int Z)> found =
            ChestFilter.Find(state.World.Stations.Chests, state.World.GetChunkManager(), player.Position, player.ChestFilterTerm);
        if (player.ChestFilterSent is { } sent && sent.SetEquals(found)) return;
        player.ChestFilterSent = found;
        using var writer = new PacketWriter(NetMessage.ChestFilterMatches);
        ChestNetCodec.WriteMatches(writer, found);
        client.Send(writer.ToArray());
    }
}
