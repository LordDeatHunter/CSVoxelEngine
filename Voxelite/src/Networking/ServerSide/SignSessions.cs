namespace VoxelEngine.Networking.ServerSide;

/// <summary>The signs' side of the server: a player's writing goes through the world's rules
/// (<see cref="Simulation.Signs.SignManager.TryWrite"/>), and every player is sent all the writing at join and whenever any
/// of it changed. Main thread only.</summary>
internal sealed class SignSessions(ServerState state)
{
    /// <summary>A player writes on a sign. A refused writing is answered with the texts as they stand.</summary>
    internal void OnWrite(ClientConnection client, PacketReader reader)
    {
        var (cell, writing) = SignNetCodec.ReadSign(reader);
        if (!state.Players.TryGetValue(client.Id, out var player)) return;
        player.Aim(player.Position, player.Context.Forward);
        if (!state.World.Stations.Signs.TryWrite(player.Context, state.World.GetChunkManager(), cell, writing.Lines, writing.Align))
            player.SignsSent = -1;
    }

    /// <summary>Once a pump: sends the texts to every player whose copy went stale.</summary>
    internal void Tick()
    {
        var signs = state.World.Stations.Signs;
        byte[]? payload = null;
        foreach (var player in state.PlayerList)
        {
            if (player.SignsSent == signs.Version || !state.Clients.TryGetValue(player.Id, out var client)) continue;
            if (payload == null)
            {
                using var writer = new PacketWriter(NetMessage.SignTexts);
                SignNetCodec.WriteAll(writer, signs.Texts);
                payload = writer.ToArray();
            }
            player.SignsSent = signs.Version;
            client.Send(payload);
        }
    }
}
