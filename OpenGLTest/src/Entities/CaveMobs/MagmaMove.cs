namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// Every clip a <see cref="MagmaElemental"/>'s attack count names, in the count's order (its remainder modulo the
/// number of moves is the move), so a client's mirror plays each one the server starts. <see cref="Submerge"/> is 0: a
/// fresh count is down in the lava.
/// </summary>
public enum MagmaMove : byte
{
    /// <summary>Melts down into the lava.</summary>
    Submerge,

    /// <summary>Rises at a station.</summary>
    Emerge,

    /// <summary>The fight's opening: hauls itself out of the opening and roars.</summary>
    Entrance,

    /// <summary>A one-armed slam with the right arm.</summary>
    SlamRight,

    /// <summary>A one-armed slam with the left arm.</summary>
    SlamLeft,

    /// <summary>Both fists held high, then brought down late: a combo's delayed last beat.</summary>
    Crush,

    /// <summary>The right arm swept low across its side.</summary>
    SweepRight,

    /// <summary>The left arm swept low across its side.</summary>
    SweepLeft,

    /// <summary>The two-fisted smash that shakes boulders loose.</summary>
    Smash,

    /// <summary>Both fists driven into the lava: a surge runs down an arm.</summary>
    Surge,

    /// <summary>Both arms raised and torn down: the ring erupts in order.</summary>
    Erupt,

    /// <summary>Lobs magma bombs from the mouth.</summary>
    Spit,

    /// <summary>Slumps onto its fists, spent.</summary>
    Slump,

    /// <summary>The roar between two phases.</summary>
    Enrage,

    /// <summary>One fist drawn back and thrust out: the lance along its line.</summary>
    Lance,

    /// <summary>Five quick heaves: the barrage.</summary>
    Barrage,

    /// <summary>Both fists driven into the lava and held there: the geysers.</summary>
    Geyser,
}
