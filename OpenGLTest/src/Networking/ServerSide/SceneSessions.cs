using System.Collections.Generic;
using VoxelEngine.Entities;
using VoxelEngine.Player.Scenes;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>Tells each player who is taken to a scene, and nobody else, which shots to show and when it is over
/// (<see cref="NetMessage.Scene"/>). The rules are the world's (<see cref="Simulation.Scenes.SceneStage"/>). Main thread
/// only.</summary>
internal sealed class SceneSessions
{
    private readonly ServerState _state;

    internal SceneSessions(ServerState state)
    {
        _state = state;
        state.World.Stage.Watching += OnWatching;
    }

    // A player who left the server has no client to tell
    private void OnWatching(IMobTarget target, IReadOnlyList<SceneShot> shots)
    {
        if (target is not ServerPlayer player || !_state.Clients.TryGetValue(player.Id, out var client)) return;
        using var writer = new PacketWriter(NetMessage.Scene);
        SceneNetCodec.Write(writer, shots);
        client.Send(writer.ToArray());
    }
}
