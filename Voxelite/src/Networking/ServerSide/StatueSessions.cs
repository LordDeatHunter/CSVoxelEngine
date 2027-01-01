namespace VoxelEngine.Networking.ServerSide;

/// <summary>The garden statues' side of the server: every player is sent all that changed about them at join and whenever any
/// of it does (<see cref="Simulation.Garden.GardenStatues.Version"/>). What a player does to one arrives as its ordinary
/// <see cref="NetIntentKind.Use"/>. Main thread only.</summary>
internal sealed class StatueSessions(ServerState state)
{
    /// <summary>Once a pump: sends the changes to every player whose copy went stale.</summary>
    internal void Tick()
    {
        var statues = state.World.Landmarks.Statues;
        byte[]? payload = null;
        foreach (var player in state.PlayerList)
        {
            if (player.StatuesSent == statues.Version || !state.Clients.TryGetValue(player.Id, out var client)) continue;
            if (payload == null)
            {
                using var writer = new PacketWriter(NetMessage.GardenStatues);
                StatueNetCodec.Write(writer, statues.Changes());
                payload = writer.ToArray();
            }
            player.StatuesSent = statues.Version;
            client.Send(payload);
        }
    }
}
