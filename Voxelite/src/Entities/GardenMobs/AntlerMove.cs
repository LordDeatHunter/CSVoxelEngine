namespace VoxelEngine.Entities.GardenMobs;

/// <summary>A move of the <see cref="AntleredOne"/>: the variant its attack count names, each one clip.</summary>
public enum AntlerMove : byte
{
    /// <summary>It gets up and bellows: the entrance.</summary>
    Roar,

    /// <summary>It paws the floor with its head down: the wind-up of a charge.</summary>
    Paw,

    /// <summary>Its antlers ram into a pillar or a wall.</summary>
    Crash,

    /// <summary>It wrenches them free.</summary>
    Free,

    /// <summary>A charge that hit nothing skids to a stop.</summary>
    Skid,

    /// <summary>It sweeps its antlers across its front.</summary>
    Antlers,

    /// <summary>It rears up and comes down with both hooves.</summary>
    Stomp,

    /// <summary>It kicks out behind.</summary>
    Kick,

    /// <summary>It rears and bellows: for a batch of room mobs, and at half health, raging from then on.</summary>
    Bellow,

    /// <summary>It crouches, springs and comes down on somebody with its whole weight.</summary>
    Leap,
}
