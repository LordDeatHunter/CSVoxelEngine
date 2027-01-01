namespace VoxelEngine.Networking.ServerSide;

/// <summary>The dungeon strip's side of the server: works out what every player is told about the dungeon they are in
/// (<see cref="Simulation.Dungeons.Readouts.DungeonReadouts"/>) a few times a second, and sends it when it changed. A client
/// could not work it out itself: it has no world seed, so it does not know where the dungeons are. Main thread only.</summary>
internal sealed class DungeonSessions(ServerState state)
{
    private double _wait;

    /// <summary>Once a pump.</summary>
    internal void Tick(double deltaTime)
    {
        _wait -= deltaTime;
        if (_wait > 0 || state.World.DungeonReadouts is not { } readouts) return;
        _wait = HudConfig.DungeonReadSeconds;
        foreach (var player in state.PlayerList)
        {
            if (!state.Clients.TryGetValue(player.Id, out var client)) continue;
            var readout = readouts.Read(player.Position, player.DungeonSent);
            if (readout == player.DungeonSent) continue;
            player.DungeonSent = readout;
            using var writer = new PacketWriter(NetMessage.DungeonReadout);
            DungeonReadoutCodec.Write(writer, readout);
            client.Send(writer.ToArray());
        }
    }
}
