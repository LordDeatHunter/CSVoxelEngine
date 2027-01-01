namespace VoxelEngine.Entities.GardenMobs;

/// <summary>What a <see cref="GardenMark"/> announces. Written on the wire in four bits
/// (<see cref="Networking.NetGardenMark"/>), so at most sixteen kinds.</summary>
public enum GardenMarkKind : byte
{
    /// <summary>A disc a root whips out of (Old Bloom).</summary>
    RootWhip,

    /// <summary>One stretch of a line of roots breaking the floor (Old Bloom's spokes, the Antlered One's stomp).</summary>
    RootSpoke,

    /// <summary>The ring of floor one arm of the bloom's vines sweeps over the mark's run: jump it.</summary>
    VineSweep,

    /// <summary>Where a thorn seed in the air comes down.</summary>
    ThornSeed,

    /// <summary>A patch of thorns standing for the mark's whole time: it pricks whoever stands in it.</summary>
    ThornPatch,

    /// <summary>The ground right round a quake or under a stomp.</summary>
    Slam,

    /// <summary>A wave running out over the floor through the mark's run, to every side or over a sector: jump it.</summary>
    Shockwave,

    /// <summary>Where a boulder falls from the ceiling. Its <see cref="GardenMark.Inner"/> is the drop's height.</summary>
    Boulder,

    /// <summary>The lane the Antlered One charges down through the mark's run.</summary>
    Charge,

    /// <summary>The ground in front of it its antlers sweep.</summary>
    AntlerSweep,

    /// <summary>The ground behind it its hind legs kick.</summary>
    HindKick,

    /// <summary>A disc a root comes out of at somebody who keeps out of the Old Bloom's reach
    /// (<see cref="BloomBarrage"/>).</summary>
    RootBarrage,

    /// <summary>Where the Antlered One, in the air for the mark's whole time, comes down. Its
    /// <see cref="GardenMark.Inner"/> is how high it goes.</summary>
    Leap,

    /// <summary>The strip of ground before it a forest ent's whole trunk comes down on.</summary>
    Topple,
}
