using System.Collections.Generic;
using VoxelEngine.Simulation.Fishing;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// Sends each angler its reel minigame's bar (<see cref="NetMessage.FishingState"/>) every pump while one is up (the
/// running game, then the finished one's for a moment), and once more with none when it goes, so the client's HUD
/// follows the server's game. The fight itself is the world's (<see cref="FishingManager"/>); the client only sends its
/// buttons (<see cref="NetIntentKind.FishInput"/>).
/// </summary>
internal sealed class FishingSessions(ServerState state)
{
    private readonly HashSet<int> _showing = [];

    internal void Tick()
    {
        foreach (var player in state.PlayerList)
        {
            if (!state.Clients.TryGetValue(player.Id, out var client)) continue;
            var bar = state.World.Fishing.BarOf(player.Id);
            if (bar == null && !_showing.Remove(player.Id)) continue;
            if (bar != null) _showing.Add(player.Id);
            using var writer = new PacketWriter(NetMessage.FishingState);
            FishingBarState.WriteNet(writer, bar);
            client.Send(writer.ToArray());
        }
    }
}
