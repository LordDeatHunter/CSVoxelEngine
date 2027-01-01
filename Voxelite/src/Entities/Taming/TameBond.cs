using System;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Entities.Taming;

/// <summary>
/// What taming made of an animal: whose it is (<see cref="Owner"/>, the player's name; empty for a singleplayer
/// world's one player), whether it is saddled (<see cref="Saddles"/>, one for all its seats), whether it was told to stay,
/// and who sits in which seat right now (seat 0 is the front, whose rider steers). The first three are saved with the
/// animal; the seats are not (a reload, like a disconnect, ends a ride). A client's mirror keeps the server's copy, its
/// owner and riders as connected player ids (<see cref="OwnerId"/>, <see cref="RiderAt"/>). GL-free; main thread only.
/// </summary>
public sealed class TameBond(string owner)
{
    /// <summary>The bits a server broadcasts beside a tamed animal (<see cref="NetFlags"/>).</summary>
    public const byte TamedBit = 1, SaddledBit = 2, StayingBit = 4, RiddenBit = 8, ExhaustedBit = 16, SettledBit = 32,
        LoadedBit = 64;

    private readonly bool[] _taken = new bool[MountSpec.MaxSeats];
    private readonly int[] _riders = new int[MountSpec.MaxSeats];
    private string? _mirroredOwnerName;

    /// <summary>The key of the player it belongs to, their name (<see cref="MirrorKey"/> in a client's mirror); empty is
    /// everybody's (tamed in a singleplayer world).</summary>
    public string Owner { get; set; } = owner;

    /// <summary>The name of the player it belongs to on either side, online or not: what their group is found by.</summary>
    public string OwnerName => _mirroredOwnerName ?? Owner;

    /// <summary>How many saddles it wears. One opens every seat and no second goes on; an animal from a save of the days
    /// when each seat took its own may wear more, and gives each back.</summary>
    public int Saddles
    {
        get;
        set => field = Math.Clamp(value, 0, MountSpec.MaxSeats);
    }

    /// <summary>Whether it wears a saddle, which a rider needs.</summary>
    public bool Saddled => Saddles > 0;

    private static int _lastChestId;
    private ChestState? _chests;

    /// <summary>What the chests it carries hold, null without any. The authoritative side's alone: a client's mirror only
    /// knows that they are there (<see cref="ChestId"/>).</summary>
    public ChestState? Chests
    {
        get => _chests;
        set
        {
            if (ReferenceEquals(value, _chests)) return;
            _chests = value;
            ChestId = value == null ? 0 : ++_lastChestId;
        }
    }

    /// <summary>What its chests are called while a player works them (<see cref="ChestTarget.MountId"/>), the same on a
    /// client's mirror: above 0 while it carries any, and new each time they are put on. Not saved.</summary>
    public int ChestId { get; private set; }

    /// <summary>Whether it carries chests.</summary>
    public bool CarriesChests => ChestId > 0;

    /// <summary>Whether the chests it carries hold anything, on either side.</summary>
    public bool ChestsLoaded => _chests is { IsEmpty: false } || _mirroredLoaded;

    private bool _mirroredLoaded;

    /// <summary>Whether it stays where it is, as it does until told to follow its owner.</summary>
    public bool Staying { get; set; } = true;

    /// <summary>Whether it has settled down where it stays, in its kind's resting pose (<see cref="Wildlife.Animal.TickStay"/>);
    /// not saved, a staying animal settles again.</summary>
    public bool Settled { get; set; }

    /// <summary>Whether it is on its way after its owner (<see cref="PetFollow.Goal"/>); not saved.</summary>
    public bool Following { get; set; }

    /// <summary>Whether it is far enough behind its owner to run after them; not saved.</summary>
    public bool Hurrying { get; set; }

    /// <summary>The drop a companion is after or carries (<see cref="PetFetching"/>); not saved, the drop itself is.</summary>
    public FetchErrand Errand { get; } = new();

    /// <summary>Whether somebody sits in any seat.</summary>
    public bool Ridden => Array.IndexOf(_taken, true) >= 0;

    /// <summary>Whether somebody sits in the front seat and steers it.</summary>
    public bool Driven => _taken[0];

    /// <summary>The connected player id of its front rider (0: the local player, or nobody when not <see cref="Driven"/>).</summary>
    public int RiderId => _riders[0];

    /// <summary>The connected player id of its owner as a server last named it (0: unknown, offline or singleplayer).</summary>
    public int OwnerId { get; set; }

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

    /// <summary>Seats rider <paramref name="riderId"/> in <paramref name="seat"/>.</summary>
    public void Seat(int seat, int riderId)
    {
        _taken[seat] = true;
        _riders[seat] = riderId;
    }

    /// <summary>Takes the rider of <paramref name="seat"/> off; the others stay where they sit.</summary>
    public void Unseat(int seat)
    {
        if (seat < 0 || seat >= _taken.Length) return;
        _taken[seat] = false;
        _riders[seat] = 0;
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
    public bool IsOwnedBy(string key) => Owns(Owner, key);

    /// <summary><see cref="IsOwnedBy"/> for an animal whose bond names <paramref name="owner"/>.</summary>
    public static bool Owns(string owner, string key) =>
        owner.Length == 0 || key.Length == 0 || string.Equals(owner, key, StringComparison.Ordinal);

    /// <summary>The bits a server broadcasts: tamed (always), saddled, staying, settled, ridden and with something in
    /// its chests.</summary>
    public byte NetFlags =>
        (byte)(TamedBit | (Saddled ? SaddledBit : 0) | (Staying ? StayingBit : 0) | (Ridden ? RiddenBit : 0)
               | (Settled ? SettledBit : 0) | (ChestsLoaded ? LoadedBit : 0));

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
        _mirroredOwnerName = net.OwnerName ?? "";
        Saddles = net.Saddles;
        Staying = (net.Flags & StayingBit) != 0;
        Settled = (net.Flags & SettledBit) != 0;
        ChestId = net.ChestId;
        _mirroredLoaded = (net.Flags & LoadedBit) != 0;
        OwnerId = net.OwnerId;
        for (var i = 0; i < _taken.Length; i++)
        {
            var rider = net.RiderAt(i);
            if (rider == 0) Unseat(i);
            else Seat(i, rider);
        }
    }
}
