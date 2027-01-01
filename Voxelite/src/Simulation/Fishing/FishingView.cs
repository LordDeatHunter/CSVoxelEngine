using System.Collections.Generic;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>The fishing this side shows: its own where the world is authoritative, the server's on a client.</summary>
internal sealed class FishingView(World world)
{
    /// <summary>Every lure out: this world's own, or a client's mirrors of the server's.</summary>
    internal IReadOnlyList<FishingLure> Lures => world.IsClientMode ? world.ClientMirror.Lures.Lures : world.Fishing.Lures;

    /// <summary>The local player's reel minigame bar: its own game's, or the server's (null while none is up).</summary>
    internal FishingBarState? LocalBar => world.IsClientMode ? world.ClientMirror.FishingBar : world.Fishing.BarOf(LocalAnglerId);

    /// <summary>The local player's id among the anglers (0 in singleplayer, the server's id for this client).</summary>
    internal int LocalAnglerId => world.IsClientMode ? world.ClientMirror.SelfId : 0;

    /// <summary>What the held rod of player <paramref name="playerId"/> shows, its hook baited with
    /// <paramref name="heldBait"/> while no lure is out (<see cref="AnglerLook.Of"/>).</summary>
    internal AnglerLook LookOf(int playerId, ushort heldBait) => AnglerLook.Of(playerId, Lures, heldBait);
}
