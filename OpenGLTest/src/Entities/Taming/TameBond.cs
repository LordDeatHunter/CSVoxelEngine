using System;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// What taming made of an animal: whose it is (<see cref="Owner"/>, the player's name; empty for a singleplayer
/// world's one player), whether it wears a saddle, whether it was told to stay, and who rides it right now. The
/// first three are saved with the animal; the ride is not (a reload, like a disconnect, ends it). A client's mirror
/// keeps the server's copy, its owner and rider as connected player ids (<see cref="OwnerId"/>,
/// <see cref="RiderId"/>). GL-free; main thread only.
/// </summary>
public sealed class TameBond(string owner)
{
    /// <summary>The bits a server broadcasts beside a tamed animal (<see cref="NetFlags"/>).</summary>
    public const byte TamedBit = 1, SaddledBit = 2, StayingBit = 4, RiddenBit = 8;

    /// <summary>The name of the player it belongs to; empty is everybody's (tamed in a singleplayer world).</summary>
    public string Owner { get; set; } = owner;

    /// <summary>Whether it wears a saddle, which a rider needs.</summary>
    public bool Saddled { get; set; }

    /// <summary>Whether it was told to stay where it is rather than follow its owner.</summary>
    public bool Staying { get; set; }

    /// <summary>Whether it is on its way after its owner (<see cref="PetFollow.Goal"/>); not saved.</summary>
    public bool Following { get; set; }

    /// <summary>Whether somebody sits on it.</summary>
    public bool Ridden { get; private set; }

    /// <summary>The connected player id of its rider (0: the local player, or nobody when not <see cref="Ridden"/>).</summary>
    public int RiderId { get; private set; }

    /// <summary>The connected player id of its owner as a server last named it (0: unknown, offline or singleplayer).</summary>
    public int OwnerId { get; set; }

    /// <summary>Seats rider <paramref name="riderId"/> on it.</summary>
    public void Seat(int riderId)
    {
        Ridden = true;
        RiderId = riderId;
    }

    /// <summary>Takes its rider off.</summary>
    public void Unseat()
    {
        Ridden = false;
        RiderId = 0;
    }

    /// <summary>
    /// Whether a player keyed <paramref name="key"/> (a connected player's name, empty for the local player) may
    /// treat the animal as theirs: its owner, anybody for an animal tamed in a singleplayer world, and the local
    /// player of a singleplayer world for anything (it is the only one there).
    /// </summary>
    public bool IsOwnedBy(string key) =>
        Owner.Length == 0 || key.Length == 0 || string.Equals(Owner, key, StringComparison.Ordinal);

    /// <summary>The bits a server broadcasts: tamed (always), saddled, staying and ridden.</summary>
    public byte NetFlags =>
        (byte)(TamedBit | (Saddled ? SaddledBit : 0) | (Staying ? StayingBit : 0) | (Ridden ? RiddenBit : 0));

    /// <summary>The owner id a server sends for an animal anybody may treat as theirs (tamed in a singleplayer world).</summary>
    public const int SharedOwnerId = -1;

    /// <summary>The key a client's mirror knows the player of connected id <paramref name="playerId"/> by: a mirrored
    /// bond's <see cref="Owner"/>, and the key a client judges its own clicks with, so it predicts the server's verdict.</summary>
    public static string MirrorKey(int playerId) => "#" + playerId;

    /// <summary>A client's mirror takes the server's <see cref="NetFlags"/> and ids (<paramref name="ownerId"/>
    /// <see cref="SharedOwnerId"/> for anybody's).</summary>
    public void Mirror(byte flags, int ownerId, int riderId)
    {
        Owner = ownerId == SharedOwnerId ? "" : MirrorKey(ownerId);
        Saddled = (flags & SaddledBit) != 0;
        Staying = (flags & StayingBit) != 0;
        OwnerId = ownerId;
        if ((flags & RiddenBit) != 0) Seat(riderId);
        else Unseat();
    }
}
