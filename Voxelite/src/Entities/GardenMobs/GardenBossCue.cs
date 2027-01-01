namespace VoxelEngine.Entities.GardenMobs;

/// <summary>A moment of a <see cref="GardenBoss"/> the show answers (<see cref="GardenBoss.TryTakeCue"/>), raised from its
/// clips' own events and its mirrored state, so the authoritative world and a client's mirror play it alike.</summary>
public enum GardenBossCue : byte
{
    /// <summary>It cries out: its entrance, a dead heart's shriek, the rage.</summary>
    Roar,

    /// <summary>The Old Bloom's petals start to peel off its hearts.</summary>
    Peel,

    /// <summary>The Old Bloom's petals are open: its spores burst out.</summary>
    Burst,

    /// <summary>The Old Bloom's vine starts round.</summary>
    Lash,

    /// <summary>One of the Old Bloom's hearts died.</summary>
    HeartLost,

    /// <summary>A blow landed whole, on the Antlered One's back.</summary>
    BackHit,

    /// <summary>A hoof strikes the floor: the paw before a charge.</summary>
    Hoof,

    /// <summary>The Antlered One's antlers ram into stone.</summary>
    Ram,

    /// <summary>The Antlered One springs off the floor.</summary>
    Spring,

    /// <summary>Dying, a petal drops or a leg gives way.</summary>
    Wilt,

    /// <summary>Dying, the whole body comes down.</summary>
    Fall,

    /// <summary>A planted ent breaks out of the ground and starts to grow.</summary>
    Sprout,
}
