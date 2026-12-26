namespace VoxelEngine.Entities.Ents;

/// <summary>What a <see cref="ForestEnt"/> does, one clip each; its attack count carries the one started last to a client's
/// mirror, so the order is part of the wire.</summary>
public enum EntMove
{
    /// <summary>It wakes: the bark opens over a face, the boughs come down as arms, its roots tear out of the ground.</summary>
    Rise,

    /// <summary>It roots itself again and is a tree.</summary>
    Settle,

    /// <summary>One arm comes down before it.</summary>
    Slam,

    /// <summary>One arm goes round before it.</summary>
    Sweep,

    /// <summary>Its hands go into the ground, and roots come up under everybody, wave after wave.</summary>
    Grasp,

    /// <summary>It shakes its crown, and acorns come down.</summary>
    Shake,

    /// <summary>It rears and comes down on its front roots, and root lines run out all round.</summary>
    Stomp,

    /// <summary>It roars at half its health, and is faster from then on.</summary>
    Rage,
}
