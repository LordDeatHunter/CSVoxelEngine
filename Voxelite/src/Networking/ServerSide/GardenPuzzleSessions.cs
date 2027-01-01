namespace VoxelEngine.Networking.ServerSide;

/// <summary>The Lost Gardens' puzzles' side of the server: every player is sent what is remembered of all of them at join
/// and whenever any of it changed. The clicks on them arrive as ordinary <see cref="NetIntentKind.Use"/> intents, and what
/// their blocks look like as ordinary cell changes. Main thread only.</summary>
internal sealed class GardenPuzzleSessions(ServerState state)
{
    /// <summary>Once a pump: sends the puzzles to every player whose copy went stale.</summary>
    internal void Tick()
    {
        var puzzles = state.World.Landmarks.Puzzles;
        byte[]? payload = null;
        foreach (var player in state.PlayerList)
        {
            if (player.GardenPuzzlesSent == puzzles.Version || !state.Clients.TryGetValue(player.Id, out var client)) continue;
            if (payload == null)
            {
                using var writer = new PacketWriter(NetMessage.GardenPuzzles);
                GardenPuzzleNetCodec.Write(writer, puzzles.Capture());
                payload = writer.ToArray();
            }
            player.GardenPuzzlesSent = puzzles.Version;
            client.Send(payload);
        }
    }
}
