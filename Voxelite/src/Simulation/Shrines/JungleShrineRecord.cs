using System.Collections.Generic;
using VoxelEngine.Simulation.Traps;
using VoxelEngine.WorldGen.Shrines;

namespace VoxelEngine.Simulation.Shrines;

/// <summary>
/// What a world remembers of one jungle shrine (<see cref="JungleShrineManager"/>): whether its doors were opened and which
/// of its beasts have stirred, both saved; and its living side, never saved: how far the doors have sunk and the traps at
/// work. The stones in its bowls are the bowls' own block states. Main thread only.
/// </summary>
public sealed class JungleShrineRecord
{
    internal JungleShrineRecord(JungleShrineSite site) => Site = site;

    public JungleShrineSite Site { get; }

    /// <summary>The record's key: the shrine's placement cell.</summary>
    public (int CellX, int CellZ) Key => Site.Key;

    /// <summary>Whether its bowls were filled right or its lower door was forced: the doors sink away for
    /// good and every block of it is mineable.</summary>
    public bool Opened { get; internal set; }

    /// <summary>The lairs (indices into <see cref="ShrineFeatures.Lairs"/>) whose beast has stirred.</summary>
    public HashSet<int> Woken { get; } = [];

    /// <summary>The row of the doors that sinks next, from the top, and the seconds until it does.</summary>
    internal int DoorRow { get; set; }

    /// <inheritdoc cref="DoorRow"/>
    internal float DoorSeconds { get; set; }

    /// <summary>Seconds until the bolt of its lower door can be heaved again.</summary>
    internal float HeaveSeconds { get; set; }

    /// <summary>The dart masks under way, by their index in <see cref="ShrineFeatures.Masks"/>.</summary>
    internal DartRows<int> Darts { get; } = new();

    /// <summary>The spike tiles at work (authoritative side only).</summary>
    internal SpikeTiles? Spikes { get; init; }
}
