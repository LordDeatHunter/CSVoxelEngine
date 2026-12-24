namespace VoxelEngine.Entities.SkyMobs;

/// <summary>
/// What a <see cref="Galeraptor"/> is doing: the one value its clips, its ground mark and its attacks follow. The
/// authoritative side steps it; a server puts it in the entity's item field and a client's mirror shows it
/// (<see cref="Galeraptor.MirrorPhase"/>), so both play the same fight. The numbers are the wire's: append, never
/// renumber.
/// </summary>
public enum RaptorPhase : byte
{
    /// <summary>Circling its target (or wandering): between attacks, or waiting for another raptor's turn to end.</summary>
    Hover = 0,

    /// <summary>The swoop's tell: it rears up, screeches and folds its wings, still turning with its target.</summary>
    SwoopTell = 1,

    /// <summary>Wings folded, the swoop's line fixed and marked on the ground.</summary>
    SwoopLock = 2,

    /// <summary>Sweeping along the fixed line, raking whoever is in reach.</summary>
    Rake = 3,

    /// <summary>The opening after a swoop that touched nobody: skidded to a stop on the ground, in a blade's reach.</summary>
    Grounded = 4,

    /// <summary>The longer opening after a blocked or parried rake or a flight into a wall: down and dazed.</summary>
    Stunned = 5,

    /// <summary>Beating back up off the ground.</summary>
    TakeOff = 6,

    /// <summary>The feather volley's tell, up to the release.</summary>
    Volley = 7,

    /// <summary>The wing gust's tell, low over the ground, its cone marked, up to the blow.</summary>
    Gust = 8,

    /// <summary>Flying down to the ground for a rock.</summary>
    BoulderFetch = 9,

    /// <summary>Hauling the rock up over its target.</summary>
    BoulderCarry = 10,

    /// <summary>Holding the rock over the marked spot.</summary>
    BoulderAim = 11,

    /// <summary>The rock let go, falling on the marked spot.</summary>
    BoulderFall = 12,
}
