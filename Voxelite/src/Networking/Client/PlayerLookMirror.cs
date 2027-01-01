using System.Collections.Generic;
using VoxelEngine.Player.Look;

namespace VoxelEngine.Networking.Client;

/// <summary>
/// What the other players' characters look like, by player id, as the server told it (<see cref="NetMessage.PlayerLooks"/>):
/// once per player, ahead of the first player list that names them. Owned by <see cref="ClientMirror"/>, which gives each
/// <see cref="RemotePlayer"/> its look and drops those of players no longer listed. Main thread only.
/// </summary>
internal sealed class PlayerLookMirror
{
    private readonly Dictionary<int, PlayerLook> _looks = [];

    /// <summary>Takes a message's looks.</summary>
    internal void Read(PacketReader reader) => PlayerLookCodec.ReadAll(reader, _looks);

    /// <summary>The look of the player with this id, the default for one the server told nothing about.</summary>
    internal PlayerLook Of(int id) => _looks.GetValueOrDefault(id, PlayerLook.Default);

    /// <summary>Forgets every player who is not among <paramref name="listed"/>.</summary>
    internal void Keep(HashSet<int> listed)
    {
        foreach (var id in _looks.Keys)
            if (!listed.Contains(id)) _looks.Remove(id);
    }

    internal void Clear() => _looks.Clear();
}
