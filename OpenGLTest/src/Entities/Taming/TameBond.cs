using System;
using VoxelEngine.Networking;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// What taming made of an animal: whose it is (<see cref="Owner"/>, the player's name; empty for a singleplayer
/// world's one player), how many saddles it wears (one per seat, <see cref="Saddles"/>), whether it was told to stay,
/// and who sits in which seat right now (seat 0 is the front, whose rider steers). The first three are saved with the
/// animal; the seats are not (a reload, like a disconnect, ends a ride). A client's mirror keeps the server's copy, its
/// owner and riders as connected player ids (<see cref="OwnerId"/>, <see cref="RiderAt"/>). GL-free; main thread only.
/// </summary>
public sealed class TameBond(string owner)
{
    /// <summary>The bits a server broadcasts beside a tamed animal (<see cref="NetFlags"/>).</summary>
    public const byte TamedBit = 1, SaddledBit = 2, StayingBit = 4, RiddenBit = 8, ExhaustedBit = 16;

    private readonly bool[] _taken = new bool[MountSpec.MaxSeats];
    private readonly int[] _riders = new int[MountSpec.MaxSeats];
    // Whether the rider of each seat is the owner (judged when seated, by the side that seated it)
    private readonly bool[] _byOwner = new bool[MountSpec.MaxSeats];

    /// <summary>The name of the player it belongs to; empty is everybody's (tamed in a singleplayer world).</summary>
    public string Owner { get; set; } = owner;

    /// <summary>How many saddles it wears: seat <c>i</c> takes a rider only while it wears more than <c>i</c>.</summary>
    public int Saddles
    {
        get;
        set => field = Math.Clamp(value, 0, MountSpec.MaxSeats);
    }

    /// <summary>Whether it wears a saddle, which a rider needs.</summary>
    public bool Saddled => Saddles > 0;

    /// <summary>Whether it was told to stay where it is rather than follow its owner.</summary>
    public bool Staying { get; set; }

    /// <summary>Whether it is on its way after its owner (<see cref="PetFollow.Goal"/>); not saved.</summary>
    public bool Following { get; set; }

    /// <summary>Whether somebody sits in any seat.</summary>
    public bool Ridden => Array.IndexOf(_taken, true) >= 0;

    /// <summary>Whether somebody sits in the front seat and steers it.</summary>
    public bool Driven => _taken[0];

    /// <summary>The connected player id of its front rider (0: the local player, or nobody when not <see cref="Driven"/>).</summary>
    public int RiderId => _riders[0];

    /// <summary>The connected player id of its owner as a server last named it (0: unknown, offline or singleplayer).</summary>
    public int OwnerId { get; set; }

    /// <summary>Whether its owner sits in the front seat, which lets anybody take a free seat behind them.</summary>
    public bool OwnerInFront => _taken[0] && _byOwner[0];

    /// <summary>Whether seat <paramref name="seat"/> has a rider.</summary>
    public bool IsTaken(int seat) => seat >= 0 && seat < _taken.Length && _taken[seat];

    /// <summary>The connected player id of the rider of <paramref name="seat"/> (0 for the local player or nobody).</summary>
    public int RiderAt(int seat) => IsTaken(seat) ? _riders[seat] : 0;

    /// <summary>The seat rider <paramref name="riderId"/> sits in, or -1.</summary>
    public int SeatOf(int riderId)
    {
        for (var i = 0; i < _taken.Length; i++)
            if (_taken[i] && _riders[i] == riderId)
                return i;
        return -1;
    }

    /// <summary>Seats rider <paramref name="riderId"/> in <paramref name="seat"/>, <paramref name="owner"/> when it is
    /// the animal's owner.</summary>
    public void Seat(int seat, int riderId, bool owner)
    {
        _taken[seat] = true;
        _riders[seat] = riderId;
        _byOwner[seat] = owner;
    }

    /// <summary>Takes the rider of <paramref name="seat"/> off; the others stay where they sit.</summary>
    public void Unseat(int seat)
    {
        if (seat < 0 || seat >= _taken.Length) return;
        _taken[seat] = false;
        _riders[seat] = 0;
        _byOwner[seat] = false;
    }

    /// <summary>Takes every rider off.</summary>
    public void UnseatAll()
    {
        for (var i = 0; i < _taken.Length; i++) Unseat(i);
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

    /// <summary>A client's mirror takes the server's bond: its flags, saddles, owner (<see cref="SharedOwnerId"/> for
    /// anybody's) and the rider of each seat (0 an empty seat; a connected id is never 0).</summary>
    public void Mirror(in NetBond net)
    {
        Owner = net.OwnerId == SharedOwnerId ? "" : MirrorKey(net.OwnerId);
        Saddles = net.Saddles;
        Staying = (net.Flags & StayingBit) != 0;
        OwnerId = net.OwnerId;
        for (var i = 0; i < _taken.Length; i++)
        {
            var rider = net.RiderAt(i);
            if (rider == 0) Unseat(i);
            else Seat(i, rider, net.OwnerId == SharedOwnerId || rider == net.OwnerId);
        }
    }
}
