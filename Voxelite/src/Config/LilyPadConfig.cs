namespace VoxelEngine.Config;

/// <summary>
/// Lily pad tuning (<see cref="VoxelEngine.Player.Swimming.LilyPads"/>). A pad is a thin floor on the water: bodies
/// stand on it, a swimmer whose feet are well under it goes through it and breaks it, a body that
/// falls on it from high up goes through it too, and a swimmer that surfaces gently (rising, no sprint) is spared and
/// pulled up onto it.
/// </summary>
public static class LilyPadConfig
{
    /// <summary>How far under a pad's bottom face a body's feet must be for the pad not to collide with it: a swimmer
    /// in the water below passes through, a body at ground level (a walker on the bank) meets it as a floor.</summary>
    public const float SwimThroughDepth = 0.3f;

    /// <summary>The height in blocks a state must gain for the body to count as rising (one eye movement to the next), the
    /// rule that spares the pad of a swimmer surfacing under it.</summary>
    public const float RiseEpsilon = 0.002f;

    /// <summary>How fast (blocks a second) a body must come down on a pad to go through it into the water instead of
    /// standing on it: a fall of about three blocks, more than a jump, less than the first one that hurts.</summary>
    public const float PlungeMinSpeed = 14f;

    /// <summary>The most of one state's descent that is looked back over for pads the body went through.</summary>
    public const float PlungeSweepBlocks = 6f;
}
