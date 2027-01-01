using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.Networking.Client;

/// <summary>The other players this side draws: a client's fellow players, or the stand-ins a scenario adds. Owned by
/// <see cref="World"/>; main thread only.</summary>
internal sealed class OtherPlayers(World world, ChunkManager chunks)
{
    /// <summary>The other players on this client's server, drawn each frame. Empty in singleplayer.</summary>
    internal List<RemotePlayer> Players { get; } = [];

    /// <summary>Adds a stand-in for another player, drawn as a remote one is (a scenario's passenger, which singleplayer
    /// has no other way to show).</summary>
    internal RemotePlayer AddStandIn(int id, string name)
    {
        var remote = new RemotePlayer(id, name, world.Player.Rig);
        Players.Add(remote);
        return remote;
    }

    /// <summary>Seats each other rider on its mount as this side shows it, then eases every player toward the last broadcast,
    /// which drives their own walk cycles.</summary>
    internal void Update(double deltaTime)
    {
        world.Rides.PinRemoteRiders(Players);
        world.Railway.Riding.PinRemoteRiders(Players);
        foreach (var player in Players)
            player.Update(deltaTime, chunks);
    }
}
